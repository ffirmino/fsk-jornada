using FskJornada.Application.Abstracoes;
using FskJornada.Application.Rotinas;
using Hangfire;
using Hangfire.PostgreSql;
using Hangfire.Storage;
using Npgsql;

namespace FskJornada.Api.Infra;

/// <summary>Hangfire com armazenamento no próprio PostgreSQL (schema "hangfire"). O schema é criado pelo
/// usuário dono junto com as migrations; a aplicação roda com fsk_app, só com DML.</summary>
public static class RotinasJornada
{
    private static readonly (string Id, string Nome, string Cron)[] Agenda =
    [
        ("verificar-cadeia", "Verificação da cadeia de marcações", "0 3 * * *"),
        ("tabelas-legais", "Monitor das tabelas legais", "0 6 * * *"),
        ("lembretes", "Lembretes de ajustes e fechamento", "0 8 * * 1-5"),
        ("expurgo-selfies", "Expurgo das selfies (retenção LGPD)", "30 3 * * *"),
        ("banco-horas", "Vencimentos do banco de horas", "0 4 * * *"),
        ("assinaturas", "Avisos do período de teste", "0 9 * * *"),
    ];

    public static string NomeDe(string id) => Agenda.FirstOrDefault(a => a.Id == id).Nome ?? id;

    public static IServiceCollection AddRotinasJornada(this IServiceCollection services, IConfiguration config)
    {
        var conn = config.GetConnectionString("Default")!;
        services.AddHangfire(h => h
            .SetDataCompatibilityLevel(CompatibilityLevel.Version_180)
            .UseSimpleAssemblyNameTypeSerializer()
            .UseRecommendedSerializerSettings()
            .UsePostgreSqlStorage(o => o.UseNpgsqlConnection(conn),
                new PostgreSqlStorageOptions { SchemaName = "hangfire", PrepareSchemaIfNecessary = false }));
        services.AddHangfireServer(o =>
        {
            o.WorkerCount = Math.Max(2, config.GetValue("Rotinas:Workers", 2));
            o.ServerName = $"fsk-jornada-{Environment.MachineName}";
        });
        services.AddSingleton<IPainelRotinas, PainelHangfire>();
        return services;
    }

    /// <summary>Cria/atualiza o schema do Hangfire com o usuário dono e dá à aplicação só o que ela precisa.</summary>
    public static async Task InstalarAsync(string connDono)
    {
        await using var c = new NpgsqlConnection(connDono);
        await c.OpenAsync();
        PostgreSqlObjectsInstaller.Install(c, "hangfire");
        await using var cmd = new NpgsqlCommand("""
            DO $$ BEGIN
              IF EXISTS (SELECT 1 FROM pg_roles WHERE rolname = 'fsk_app') THEN
                GRANT USAGE ON SCHEMA hangfire TO fsk_app;
                GRANT SELECT, INSERT, UPDATE, DELETE ON ALL TABLES IN SCHEMA hangfire TO fsk_app;
                GRANT USAGE, SELECT, UPDATE ON ALL SEQUENCES IN SCHEMA hangfire TO fsk_app;
              END IF;
            END $$;
            """, c);
        await cmd.ExecuteNonQueryAsync();
    }

    public static void Agendar(IRecurringJobManager jobs)
    {
        var fuso = TimeZoneInfo.FindSystemTimeZoneById("America/Sao_Paulo");
        var opcoes = new RecurringJobOptions { TimeZone = fuso };
        jobs.AddOrUpdate<RotinaVerificacaoCadeia>("verificar-cadeia", r => r.ExecutarAsync(CancellationToken.None), Agenda[0].Cron, opcoes);
        jobs.AddOrUpdate<RotinaTabelasLegais>("tabelas-legais", r => r.ExecutarAsync(CancellationToken.None), Agenda[1].Cron, opcoes);
        jobs.AddOrUpdate<RotinaLembretes>("lembretes", r => r.ExecutarAsync(CancellationToken.None), Agenda[2].Cron, opcoes);
        jobs.AddOrUpdate<RotinaExpurgoSelfies>("expurgo-selfies", r => r.ExecutarAsync(CancellationToken.None), Agenda[3].Cron, opcoes);
        jobs.AddOrUpdate<RotinaBancoHoras>("banco-horas", r => r.ExecutarAsync(CancellationToken.None), Agenda[4].Cron, opcoes);
        jobs.AddOrUpdate<RotinaAssinaturas>("assinaturas", r => r.ExecutarAsync(CancellationToken.None), Agenda[5].Cron, opcoes);
    }

    private sealed class PainelHangfire(JobStorage storage, IRecurringJobManager jobs) : IPainelRotinas
    {
        public IReadOnlyList<RotinaDto> Listar()
        {
            using var c = storage.GetConnection();
            return c.GetRecurringJobs().Select(j => new RotinaDto(j.Id, NomeDe(j.Id), j.Cron,
                j.LastExecution is { } u ? new DateTimeOffset(u, TimeSpan.Zero) : null, j.LastJobState,
                j.NextExecution is { } p ? new DateTimeOffset(p, TimeSpan.Zero) : null)).ToList();
        }

        public void Executar(string id)
        {
            if (Agenda.All(a => a.Id != id)) throw new Domain.Comum.DomainException("Rotina desconhecida.", "nao_encontrado");
            jobs.Trigger(id);
        }
    }
}

/// <summary>Rotinas desligadas (testes de integração ou Rotinas:Habilitadas = false).</summary>
public sealed class SemRotinas : IPainelRotinas
{
    public IReadOnlyList<RotinaDto> Listar() => [];
    public void Executar(string id) => throw new Domain.Comum.DomainException("As rotinas estão desligadas nesta instalação.", "rotinas_desligadas");
}

/// <summary>Leitura do atestado em segundo plano: o envio responde na hora e a análise chega depois.</summary>
public sealed class FilaAvaliacaoHangfire(IBackgroundJobClient jobs) : IFilaAvaliacaoAtestado
{
    public Task EnfileirarAsync(Guid tenantId, Guid atestadoId, CancellationToken ct)
    {
        jobs.Enqueue<Application.Ponto.ExecutorAvaliacaoAtestado>(e => e.ExecutarAsync(tenantId, atestadoId, CancellationToken.None));
        return Task.CompletedTask;
    }
}

/// <summary>Sem rotinas (testes, instalação mínima): lê o atestado na própria requisição, num escopo separado.</summary>
public sealed class FilaAvaliacaoImediata(Application.Ponto.ExecutorAvaliacaoAtestado executor) : IFilaAvaliacaoAtestado
{
    public Task EnfileirarAsync(Guid tenantId, Guid atestadoId, CancellationToken ct) => executor.ExecutarAsync(tenantId, atestadoId, ct);
}

/// <summary>Pacote da contabilidade em segundo plano: o RH recebe "gerando" e o e-mail sai quando fica pronto.</summary>
public sealed class FilaContabilidadeHangfire(IBackgroundJobClient jobs) : Application.Contabilidade.IFilaContabilidade
{
    public Task EnfileirarAsync(Guid tenantId, Guid envioId, CancellationToken ct)
    {
        jobs.Enqueue<Application.Contabilidade.ExecutorPacoteContabilidade>(e => e.ExecutarAsync(tenantId, envioId, CancellationToken.None));
        return Task.CompletedTask;
    }
}

/// <summary>Sem rotinas: gera o pacote na própria requisição, num escopo separado.</summary>
public sealed class FilaContabilidadeImediata(Application.Contabilidade.ExecutorPacoteContabilidade executor) : Application.Contabilidade.IFilaContabilidade
{
    public Task EnfileirarAsync(Guid tenantId, Guid envioId, CancellationToken ct) => executor.ExecutarAsync(tenantId, envioId, ct);
}
