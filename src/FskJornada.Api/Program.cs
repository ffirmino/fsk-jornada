using System.Text.Json.Serialization;
using System.Threading.RateLimiting;
using FskJornada.Api.Endpoints;
using FskJornada.Api.Infra;
using FskJornada.Application;
using FskJornada.Application.Abstracoes;
using FskJornada.Infrastructure;
using FskJornada.Infrastructure.Persistencia;
using FskJornada.Infrastructure.Persistencia.Seed;
using Microsoft.AspNetCore.Diagnostics.HealthChecks;
using Scalar.AspNetCore;

var builder = WebApplication.CreateBuilder(args);

builder.Services.AddHttpContextAccessor();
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
builder.Services.AddHealthChecks().AddDbContextCheck<JornadaDbContext>("postgres", tags: ["pronto"]);

var app = builder.Build();

if (app.Configuration.GetValue<bool>("Banco:AplicarMigrationsNaInicializacao"))
{
    var connDono = app.Configuration.GetConnectionString("Migrations")
                   ?? throw new InvalidOperationException("ConnectionStrings:Migrations não configurada.");
    await FskJornada.Infrastructure.DependencyInjection.AplicarMigrationsAsync(connDono);
    if (app.Configuration.GetValue<bool>("Desenvolvimento:CriarDadosDemo"))
        await DadosDemo.CriarSeVazioAsync(connDono);
}

app.UseExceptionHandler();
app.UseStatusCodePages();
app.UseRateLimiter();
app.UseAuthentication();
app.UseAuthorization();

if (app.Environment.IsDevelopment())
{
    app.MapOpenApi().AllowAnonymous();
    app.MapScalarApiReference(o => o.WithTitle("FSK Jornada API")).AllowAnonymous();
}

// Vivo: o processo responde. Pronto: o banco também.
app.MapHealthChecks("/health", new HealthCheckOptions { Predicate = _ => false }).AllowAnonymous();
app.MapHealthChecks("/health/pronto", new HealthCheckOptions { Predicate = c => c.Tags.Contains("pronto") }).AllowAnonymous();

var api = app.MapGroup("/api/v1");
api.MapAutenticacao();
api.MapCadastros();
api.MapJornadasEFeriados();
api.MapConvites();
api.MapMarcacoes();
api.MapEspelho();
api.MapAjustesEPeriodos();
api.MapEstabelecimentos();

app.Run();

public partial class Program;
