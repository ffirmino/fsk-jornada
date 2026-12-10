using FskJornada.Application.Abstracoes;
using FskJornada.Application.Rotinas;
using Hangfire;
using Hangfire.PostgreSql;
using Hangfire.Storage;
using Npgsql;
using System.Collections.Concurrent;
using System.Security.Cryptography;
using System.Text;

namespace FskJornada.Api.Infra;

/// <summary>Hangfire com armazenamento no próprio PostgreSQL (schema "hangfire"). O schema é criado pelo
/// usuário dono junto com as migrations; a aplicação roda com fsk_app, só com DML.</summary>
public static class RotinasJornada
{
    /// <summary>Rotinas e horários padrão (Brasília). Cada horário pode ser trocado por Rotinas:Agenda:{id}.</summary>
    internal static readonly (string Id, string Nome, string Cron, Func<IServiceProvider, CancellationToken, Task> Executar)[] Agenda =
    [
        ("verificar-cadeia", "Verificação da cadeia de marcações", "0 3 * * *", (sp, ct) => sp.GetRequiredService<RotinaVerificacaoCadeia>().ExecutarAsync(ct)),
        ("tabelas-legais", "Monitor das tabelas legais", "0 6 * * *", (sp, ct) => sp.GetRequiredService<RotinaTabelasLegais>().ExecutarAsync(ct)),
        ("lembretes", "Lembretes de ajustes e fechamento", "0 8 * * 1-5", (sp, ct) => sp.GetRequiredService<RotinaLembretes>().ExecutarAsync(ct)),
        ("expurgo-selfies", "Expurgo das selfies (retenção LGPD)", "30 3 * * *", (sp, ct) => sp.GetRequiredService<RotinaExpurgoSelfies>().ExecutarAsync(ct)),
        ("banco-horas", "Vencimentos do banco de horas", "0 4 * * *", (sp, ct) => sp.GetRequiredService<RotinaBancoHoras>().ExecutarAsync(ct)),
        ("assinaturas", "Avisos do período de teste", "0 9 * * *", (sp, ct) => sp.GetRequiredService<RotinaAssinaturas>().ExecutarAsync(ct)),
    ];

    public static string NomeDe(string id) => Agenda.FirstOrDefault(a => a.Id == id).Nome ?? id;

    /// <summary>Horário configurado (Rotinas:Agenda:{id}) ou o padrão.</summary>
    public static string CronDe(string id, IConfiguration config) =>
        config[$"Rotinas:Agenda:{id}"] is { Length: > 0 } c ? c : Agenda.First(a => a.Id == id).Cron;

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

    public static void Agendar(IRecurringJobManager jobs, IConfiguration config)
    {
        var fuso = TimeZoneInfo.FindSystemTimeZoneById("America/Sao_Paulo");
        var opcoes = new RecurringJobOptions { TimeZone = fuso };
        jobs.AddOrUpdate<RotinaVerificacaoCadeia>("verificar-cadeia", r => r.ExecutarAsync(CancellationToken.None), CronDe("verificar-cadeia", config), opcoes);
        jobs.AddOrUpdate<RotinaTabelasLegais>("tabelas-legais", r => r.ExecutarAsync(CancellationToken.None), CronDe("tabelas-legais", config), opcoes);
        jobs.AddOrUpdate<RotinaLembretes>("lembretes", r => r.ExecutarAsync(CancellationToken.None), CronDe("lembretes", config), opcoes);
        jobs.AddOrUpdate<RotinaExpurgoSelfies>("expurgo-selfies", r => r.ExecutarAsync(CancellationToken.None), CronDe("expurgo-selfies", config), opcoes);
        jobs.AddOrUpdate<RotinaBancoHoras>("banco-horas", r => r.ExecutarAsync(CancellationToken.None), CronDe("banco-horas", config), opcoes);
        jobs.AddOrUpdate<RotinaAssinaturas>("assinaturas", r => r.ExecutarAsync(CancellationToken.None), CronDe("assinaturas", config), opcoes);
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

/// <summary>
/// Rotinas sem o Hangfire (Rotinas:Habilitadas = false). Nada consulta o banco em segundo plano, então um banco
/// serverless (Neon) pode desligar quando ninguém usa. Quem dispara é o administrador ("Executar agora") ou um
/// agendador externo (cron-job.org) chamando POST /api/v1/rotinas/{id}/gatilho com a chave Rotinas:ChaveGatilho.
/// A execução roda em segundo plano; o histórico fica só em memória (zera quando o processo reinicia).
/// </summary>
public sealed class RotinasPorGatilho(IServiceScopeFactory escopos, IHostApplicationLifetime vida, ILogger<RotinasPorGatilho> log) : IPainelRotinas
{
    private readonly ConcurrentDictionary<string, (DateTimeOffset Em, string Estado)> _ultimas = new();
    private readonly ConcurrentDictionary<string, byte> _rodando = new();

    public IReadOnlyList<RotinaDto> Listar() => RotinasJornada.Agenda.Select(a =>
    {
        var tem = _ultimas.TryGetValue(a.Id, out var u);
        return new RotinaDto(a.Id, a.Nome, "externo", tem ? u.Em : null, tem ? u.Estado : null, null);
    }).ToList();

    public void Executar(string id)
    {
        if (Disparar(id) is null) throw new Domain.Comum.DomainException("Rotina desconhecida.", "nao_encontrado");
    }

    /// <summary>Null = rotina desconhecida. False = já estava rodando (não dispara outra).</summary>
    public bool? Disparar(string id)
    {
        var rotina = RotinasJornada.Agenda.FirstOrDefault(a => a.Id == id);
        if (rotina.Id is null) return null;
        if (!_rodando.TryAdd(id, 0)) return false;
        _ultimas[id] = (DateTimeOffset.UtcNow, "Processing");
        _ = Task.Run(async () =>
        {
            var inicio = DateTimeOffset.UtcNow;
            try
            {
                await using var escopo = escopos.CreateAsyncScope();
                await rotina.Executar(escopo.ServiceProvider, vida.ApplicationStopping);
                _ultimas[id] = (inicio, "Succeeded");
                log.LogInformation("Rotina {Rotina} concluída em {Segundos:N1}s.", id, (DateTimeOffset.UtcNow - inicio).TotalSeconds);
            }
            catch (Exception e)
            {
                _ultimas[id] = (inicio, "Failed");
                log.LogError(e, "Rotina {Rotina} falhou.", id);
            }
            finally
            {
                _rodando.TryRemove(id, out _);
            }
        });
        return true;
    }
}

public static class GatilhoRotinas
{
    public const string Cabecalho = "X-Chave-Rotina";

    /// <summary>Só existe com Rotinas:ChaveGatilho configurada. Anônimo: quem chama é o agendador externo.</summary>
    public static IEndpointRouteBuilder MapGatilhoRotinas(this IEndpointRouteBuilder api, string chave)
    {
        var esperada = Encoding.UTF8.GetBytes(chave);
        api.MapPost("/rotinas/{id}/gatilho", (string id, HttpRequest req, RotinasPorGatilho rotinas) =>
            {
                var enviada = Encoding.UTF8.GetBytes(req.Headers[Cabecalho].ToString());
                if (!CryptographicOperations.FixedTimeEquals(esperada, enviada)) return Results.Unauthorized();
                return rotinas.Disparar(id) switch
                {
                    null => Results.NotFound(),
                    true => Results.Accepted(value: new { rotina = id, situacao = "iniciada" }),
                    false => Results.Accepted(value: new { rotina = id, situacao = "ja_em_execucao" }),
                };
            })
            .AllowAnonymous()
            .RequireRateLimiting("login")
            .WithTags("Administração")
            .WithSummary($"Dispara uma rotina (agendador externo). Cabeçalho {Cabecalho} com a chave Rotinas:ChaveGatilho.");
        return api;
    }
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
