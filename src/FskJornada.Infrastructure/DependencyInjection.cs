using FskJornada.Application.Abstracoes;
using FskJornada.Infrastructure.Persistencia;
using FskJornada.Infrastructure.Persistencia.Interceptores;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

namespace FskJornada.Infrastructure;

public static class DependencyInjection
{
    /// <summary>Registra banco e serviços de infraestrutura. Quem chama registra o IContextoExecucao.</summary>
    public static IServiceCollection AddInfraestrutura(this IServiceCollection services, IConfiguration config)
    {
        var conn = config.GetConnectionString("Default")
                   ?? throw new InvalidOperationException("ConnectionStrings:Default não configurada.");

        services.AddSingleton<IRelogio, RelogioSistema>();
        services.AddSingleton<IHasherSenha, Seguranca.HasherSenha>();

        var email = config.GetSection("Email").Get<Email.OpcoesEmail>() ?? new Email.OpcoesEmail();
        services.AddSingleton(email);
        if (string.IsNullOrWhiteSpace(email.Host)) services.AddSingleton<IEnviadorEmail, Email.EnviadorSoLog>();
        else services.AddSingleton<IEnviadorEmail, Email.EnviadorSmtp>();
        services.AddSingleton<IConfiguracaoPortal>(new Email.ConfiguracaoPortal(
            config["Portal:Url"] is { Length: > 0 } url ? url
            // O Render informa o endereço público do serviço; com o portal servido pela própria API, é o mesmo.
            : Environment.GetEnvironmentVariable("RENDER_EXTERNAL_URL") is { Length: > 0 } render ? render
            : "http://localhost:4200"));
        services.AddScoped<ContextoSessaoInterceptor>();
        services.AddScoped<AuditoriaInterceptor>();
        services.AddDbContext<JornadaDbContext>((sp, o) =>
        {
            Configurar(o, conn);
            o.AddInterceptors(sp.GetRequiredService<ContextoSessaoInterceptor>(), sp.GetRequiredService<AuditoriaInterceptor>());
        });
        services.AddScoped<IJornadaDbContext>(sp => sp.GetRequiredService<JornadaDbContext>());
        services.AddScoped<IRegistradorMarcacao, Ponto.RegistradorMarcacao>();
        services.AddScoped<ICadeiaAfd, Ponto.CadeiaAfd>();
        // Armazenamento:Tipo = Local (pasta do servidor, padrão) ou S3 (bucket S3-compatível, ex.: Cloudflare R2).
        if (string.Equals(config["Armazenamento:Tipo"], "S3", StringComparison.OrdinalIgnoreCase))
        {
            var s3 = config.GetSection("Armazenamento:S3").Get<Arquivos.OpcoesArmazenamentoS3>() ?? new Arquivos.OpcoesArmazenamentoS3();
            services.AddSingleton<IArmazenamentoArquivos>(new Arquivos.ArmazenamentoS3(s3));
        }
        else
        {
            var pasta = config["Armazenamento:Pasta"] is { Length: > 0 } p ? p
                : Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "FskJornada", "anexos");
            services.AddSingleton<IArmazenamentoArquivos>(new Arquivos.ArmazenamentoLocal(pasta));
        }
        var fonteUrl = config["TabelasLegais:FonteUrl"];
        services.AddHttpClient("fonte-tabelas", c => c.Timeout = TimeSpan.FromSeconds(30));
        services.AddSingleton<IFonteTabelasLegais>(sp =>
            new Externos.FonteTabelasHttp(sp.GetRequiredService<IHttpClientFactory>().CreateClient("fonte-tabelas"), fonteUrl));
        services.AddSingleton<IProtetorArquivos>(new Arquivos.ProtetorAesGcm(config["Selfie:Chave"]));
        var ia = config.GetSection("IA").Get<Externos.OpcoesIa>() ?? new Externos.OpcoesIa();
        services.AddSingleton(ia);
        services.AddHttpClient("ia", c => c.Timeout = TimeSpan.FromSeconds(Math.Max(10, ia.TimeoutSegundos)));
        services.AddSingleton<IExtratorAtestado>(sp =>
            new Externos.ExtratorAtestadoClaude(sp.GetRequiredService<IHttpClientFactory>().CreateClient("ia"), ia));
        services.AddSingleton(new Application.Ponto.OpcoesPonto(config.GetValue("Ponto:IntervaloMinimoSegundos", 60), config.GetValue("Ponto:OfflineMaxHoras", 72)));
        services.AddSingleton(config.GetSection("Rep").Get<Application.Fiscal.OpcoesRep>() ?? new Application.Fiscal.OpcoesRep());
        services.AddSingleton(config.GetSection("Assinatura").Get<Fiscal.OpcoesAssinatura>() ?? new Fiscal.OpcoesAssinatura());
        services.AddSingleton<Fiscal.AssinadorDigital>();
        services.AddSingleton<IAssinadorDigital>(sp => sp.GetRequiredService<Fiscal.AssinadorDigital>());
        services.AddSingleton<IGeradorComprovante, Fiscal.GeradorComprovante>();
        services.AddSingleton<IGeradorEspelhoPdf, Fiscal.GeradorEspelhoPdf>();
        return services;
    }

    internal static void Configurar(DbContextOptionsBuilder o, string conn) =>
        o.UseNpgsql(conn, npg => npg.MigrationsHistoryTable("__ef_migrations", "public"))
         .UseSnakeCaseNamingConvention();

    /// <summary>Aplica as migrations com o usuário dono do banco (o usuário da aplicação não tem DDL).</summary>
    public static async Task AplicarMigrationsAsync(string connDono, CancellationToken ct = default)
    {
        var options = new DbContextOptionsBuilder<JornadaDbContext>();
        Configurar(options, connDono);
        await using var db = new JornadaDbContext(options.Options);
        await db.Database.MigrateAsync(ct);
    }
}

internal sealed class RelogioSistema : IRelogio
{
    public DateTimeOffset Agora => DateTimeOffset.UtcNow;
}
