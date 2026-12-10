using System.Text.Json.Serialization;
using System.Threading.RateLimiting;
using FskJornada.Api.Endpoints;
using FskJornada.Api.Infra;
using FskJornada.Application;
using FskJornada.Application.Abstracoes;
using FskJornada.Infrastructure;
using FskJornada.Infrastructure.Persistencia;
using FskJornada.Infrastructure.Persistencia.Seed;
using Hangfire;
using Microsoft.AspNetCore.Diagnostics.HealthChecks;
using Microsoft.AspNetCore.HttpOverrides;
using Scalar.AspNetCore;

var builder = WebApplication.CreateBuilder(args);

builder.Services.AddHttpContextAccessor();
builder.Services.AddMemoryCache();
builder.Services.AddScoped<ContextoExecucaoHttp>();
builder.Services.AddScoped<IContextoSessao>(sp => sp.GetRequiredService<ContextoExecucaoHttp>());
builder.Services.AddScoped<IContextoExecucao>(sp => sp.GetRequiredService<ContextoExecucaoHttp>());
builder.Services.AddAplicacao();
builder.Services.AddInfraestrutura(builder.Configuration);
builder.Services.AddAutenticacaoJornada(builder.Configuration);

builder.Services.AddRateLimiter(o =>
{
    o.RejectionStatusCode = StatusCodes.Status429TooManyRequests;
    // Por IP. Escritórios saem por um IP só, então o limite é folgado: a força bruta contra uma
    // conta já é barrada pelo bloqueio após 5 falhas. O refresh tem limite próprio.
    o.AddPolicy("login", http => RateLimitPartition.GetFixedWindowLimiter(
        "login:" + (http.Connection.RemoteIpAddress?.ToString() ?? "anon"),
        _ => new FixedWindowRateLimiterOptions { PermitLimit = builder.Configuration.GetValue("Seguranca:LoginPorMinuto", 30), Window = TimeSpan.FromMinutes(1) }));
    o.AddPolicy("refresh", http => RateLimitPartition.GetFixedWindowLimiter(
        "refresh:" + (http.Connection.RemoteIpAddress?.ToString() ?? "anon"),
        _ => new FixedWindowRateLimiterOptions { PermitLimit = builder.Configuration.GetValue("Seguranca:RefreshPorMinuto", 300), Window = TimeSpan.FromMinutes(1) }));
});

builder.Services.AddProblemDetails();
builder.Services.AddExceptionHandler<TratadorDeErros>();
builder.Services.ConfigureHttpJsonOptions(o => o.SerializerOptions.Converters.Add(new JsonStringEnumConverter()));
builder.Services.AddOpenApi("v1", o => o.AddDocumentTransformer<OpenApiBearer>());
var rotinas = builder.Configuration.GetValue("Rotinas:Habilitadas", true);
if (rotinas)
{
    builder.Services.AddRotinasJornada(builder.Configuration);
    builder.Services.AddSingleton<IFilaAvaliacaoAtestado, FilaAvaliacaoHangfire>();
    builder.Services.AddSingleton<FskJornada.Application.Contabilidade.IFilaContabilidade, FilaContabilidadeHangfire>();
}
else
{
    builder.Services.AddSingleton<RotinasPorGatilho>();
    builder.Services.AddSingleton<IPainelRotinas>(sp => sp.GetRequiredService<RotinasPorGatilho>());
    builder.Services.AddSingleton<IFilaAvaliacaoAtestado, FilaAvaliacaoImediata>();
    builder.Services.AddSingleton<FskJornada.Application.Contabilidade.IFilaContabilidade, FilaContabilidadeImediata>();
}

// Atrás do proxy (Caddy): IP real do cliente para rate limit e auditoria, e o esquema https.
builder.Services.Configure<ForwardedHeadersOptions>(o =>
{
    o.ForwardedHeaders = ForwardedHeaders.XForwardedFor | ForwardedHeaders.XForwardedProto;
    o.ForwardLimit = 1;
    o.KnownIPNetworks.Clear();
    o.KnownProxies.Clear();
});
builder.Services.AddResponseCompression(o => o.EnableForHttps = true);
builder.Services.AddHsts(o => o.MaxAge = TimeSpan.FromDays(365));

builder.Services.AddHealthChecks().AddDbContextCheck<JornadaDbContext>("postgres", tags: ["pronto"]);

var app = builder.Build();

if (app.Configuration.GetValue<bool>("Banco:AplicarMigrationsNaInicializacao"))
{
    var connDono = app.Configuration.GetConnectionString("Migrations")
                   ?? throw new InvalidOperationException("ConnectionStrings:Migrations não configurada.");
    await FskJornada.Infrastructure.DependencyInjection.AplicarMigrationsAsync(connDono);
    if (rotinas) await RotinasJornada.InstalarAsync(connDono);
    await PrimeiroAcesso.CriarSeVazioAsync(connDono, app.Configuration);
    if (app.Configuration.GetValue<bool>("Desenvolvimento:CriarDadosDemo"))
        await DadosDemo.CriarSeVazioAsync(connDono);
}

if (app.Configuration.GetValue<bool>("Proxy:Encaminhado")) app.UseForwardedHeaders();

// Portal servido pela própria API (Portal:Pasta): hospedagem de um serviço só, como o Render gratuito.
// No servidor próprio quem serve o portal é o Caddy (deploy/caddy/Caddyfile) e esta opção fica vazia.
var portal = app.Configuration["Portal:Pasta"] is { Length: > 0 } pastaPortal && Directory.Exists(pastaPortal)
    ? new Microsoft.Extensions.FileProviders.PhysicalFileProvider(Path.GetFullPath(pastaPortal))
    : null;
if (!app.Environment.IsDevelopment()) app.UseHsts();
app.Use(async (http, next) =>
{
    var h = http.Response.Headers;
    h.XContentTypeOptions = "nosniff";
    h.XFrameOptions = "DENY";
    h["Referrer-Policy"] = "no-referrer";
    h["Cross-Origin-Opener-Policy"] = "same-origin";
    if (http.Request.Path.StartsWithSegments("/api")) h.CacheControl = "no-store";
    else if (portal is not null)
    {
        // Os mesmos cabeçalhos que o Caddy põe no servidor próprio.
        h["Permissions-Policy"] = "geolocation=(self), camera=(), microphone=(), payment=(), usb=()";
        h.ContentSecurityPolicy = "default-src 'self'; script-src 'self'; style-src 'self' 'unsafe-inline' https://fonts.googleapis.com; " +
            "font-src 'self' data: https://fonts.gstatic.com; img-src 'self' data: blob:; connect-src 'self'; frame-ancestors 'none'; " +
            "base-uri 'self'; form-action 'self'; object-src 'none'";
    }
    await next();
});

if (portal is not null)
{
    // Compressão só nos arquivos do portal: respostas da API com tokens ficam de fora (BREACH).
    app.UseWhen(http => !http.Request.Path.StartsWithSegments("/api"), b => b.UseResponseCompression());
    app.UseDefaultFiles(new DefaultFilesOptions { FileProvider = portal });
    app.UseStaticFiles(new StaticFileOptions
    {
        FileProvider = portal,
        OnPrepareResponse = c =>
        {
            // Arquivos com hash no nome (main-ABCD1234.js) nunca mudam; o index.html sempre é revalidado.
            c.Context.Response.Headers.CacheControl = ArquivoComHash().IsMatch(c.File.Name)
                ? "public, max-age=31536000, immutable"
                : "no-cache";
        },
    });
}

app.UseExceptionHandler();
app.UseStatusCodePages();
app.UseRateLimiter();
app.UseAuthentication();
app.UseAuthorization();
app.UseMiddleware<BloqueioAssinatura>();

if (app.Environment.IsDevelopment())
{
    app.MapOpenApi().AllowAnonymous();
    app.MapScalarApiReference(o => o.WithTitle("FSK Jornada API")).AllowAnonymous();
}

// Vivo: o processo responde. Pronto: o banco também.
app.MapHealthChecks("/health", new HealthCheckOptions { Predicate = _ => false }).AllowAnonymous();
app.MapHealthChecks("/health/pronto", new HealthCheckOptions { Predicate = c => c.Tags.Contains("pronto") }).AllowAnonymous();

if (rotinas)
{
    RotinasJornada.Agendar(app.Services.GetRequiredService<Hangfire.IRecurringJobManager>(), app.Configuration);
    if (app.Environment.IsDevelopment()) app.UseHangfireDashboard("/hangfire"); // só acesso local
}

var api = app.MapGroup("/api/v1");
api.MapAutenticacao();
api.MapCadastros();
api.MapJornadasEFeriados();
api.MapConvites();
api.MapMarcacoes();
api.MapEspelho();
api.MapAjustesEPeriodos();
api.MapCalculadoras();
api.MapAtestadosEAceites();
api.MapTimesheet();
api.MapRelatoriosEBanco();
api.MapFiscal();
api.MapContabilidade();
api.MapPlataforma();
api.MapAdministracao();
api.MapEstabelecimentos();

if (!rotinas && app.Configuration["Rotinas:ChaveGatilho"] is { Length: > 0 } chaveGatilho)
{
    if (chaveGatilho.Length < 32) throw new InvalidOperationException("Rotinas:ChaveGatilho precisa de pelo menos 32 caracteres (openssl rand -base64 32).");
    api.MapGatilhoRotinas(chaveGatilho);
}

if (portal is not null)
{
    // Rotas do Angular (ex.: /espelhos) devolvem o index.html; /api e /health desconhecidos continuam 404.
    var indice = portal.GetFileInfo("index.html");
    app.MapFallback(async http =>
    {
        var caminho = http.Request.Path;
        if (!(HttpMethods.IsGet(http.Request.Method) || HttpMethods.IsHead(http.Request.Method))
            || caminho.StartsWithSegments("/api") || caminho.StartsWithSegments("/health")
            || Path.HasExtension(caminho.Value) || !indice.Exists)
        {
            http.Response.StatusCode = StatusCodes.Status404NotFound;
            return;
        }
        http.Response.ContentType = "text/html; charset=utf-8";
        http.Response.Headers.CacheControl = "no-cache";
        await http.Response.SendFileAsync(indice);
    }).AllowAnonymous();
}

app.Run();

public partial class Program
{
    [System.Text.RegularExpressions.GeneratedRegex(@"-[0-9A-Za-z_-]{8}\.(js|css)$")]
    private static partial System.Text.RegularExpressions.Regex ArquivoComHash();
}
