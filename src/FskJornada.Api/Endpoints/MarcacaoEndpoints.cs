using FskJornada.Api.Infra;
using FskJornada.Application.Ponto;
using FskJornada.Domain.Core;
using Microsoft.AspNetCore.Mvc;

namespace FskJornada.Api.Endpoints;

public static class MarcacaoEndpoints
{
    public const string CabecalhoDispositivo = "X-Dispositivo-Token";
    public const string CabecalhoIdempotencia = "Idempotency-Key";

    public static RouteGroupBuilder MapMarcacoes(this RouteGroupBuilder api)
    {
        var disp = api.MapGroup("/dispositivos").WithTags("Dispositivos").RequireAuthorization(Permissoes.PontoRegistrar);
        disp.MapPost("/", async (RegistrarDispositivo cmd, MarcacaoCasosDeUso uc, CancellationToken ct) =>
                TypedResults.Ok(await uc.RegistrarDispositivoAsync(cmd, ct)))
            .WithSummary("Autoriza este navegador/aparelho a marcar ponto. O token volta uma única vez");
        disp.MapGet("/", async (MarcacaoCasosDeUso uc, CancellationToken ct) => TypedResults.Ok(await uc.MeusDispositivosAsync(ct)))
            .WithSummary("Meus dispositivos");
        disp.MapDelete("/{id:guid}", async (Guid id, MarcacaoCasosDeUso uc, HttpContext http, CancellationToken ct) =>
            {
                var gerencia = Permissoes.De(AutenticacaoExtensions.PerfisDo(http.User)).Contains(Permissoes.CadastrosGerenciar);
                await uc.RevogarDispositivoAsync(id, gerencia, ct);
                return TypedResults.NoContent();
            })
            .WithSummary("Revoga o dispositivo: ele para de marcar na hora");

        var mar = api.MapGroup("/marcacoes").WithTags("Marcações");
        mar.MapPost("/", async (RegistrarMarcacao cmd, [FromHeader(Name = CabecalhoDispositivo)] string? token,
                [FromHeader(Name = CabecalhoIdempotencia)] Guid? chave, MarcacaoCasosDeUso uc, CancellationToken ct) =>
                TypedResults.Ok(await uc.RegistrarAsync(token, chave, cmd, ct)))
            .RequireAuthorization(Permissoes.PontoRegistrar)
            .WithSummary("Registra o ponto agora (hora do servidor). Exige X-Dispositivo-Token; Idempotency-Key evita duplicar em reenvios");
        mar.MapGet("/hoje", async (MarcacaoCasosDeUso uc, CancellationToken ct) => TypedResults.Ok(await uc.HojeAsync(ct)))
            .RequireAuthorization(Permissoes.PontoRegistrar)
            .WithSummary("Marcações de hoje, jornada do dia e o próximo tipo sugerido");
        mar.MapGet("/", async (Guid colaboradorId, DateOnly de, DateOnly ate, MarcacaoCasosDeUso uc, EspelhoCasosDeUso espelho,
                HttpContext http, CancellationToken ct) =>
            {
                await espelho.GarantirAcessoAsync(colaboradorId, EspelhoEndpoints.Escopo(http.User), ct);
                return TypedResults.Ok(await uc.ListarAsync(colaboradorId, de, ate, ct));
            })
            .RequireAuthorization(Permissoes.EspelhoEquipe)
            .WithSummary("Marcações de um colaborador no período, com IP, dispositivo e geolocalização");
        mar.MapGet("/{id:guid}/selfie", async (Guid id, SelfieCasosDeUso uc, HttpContext http, CancellationToken ct) =>
            {
                var (conteudo, tipo) = await uc.AbrirAsync(id, EspelhoEndpoints.Escopo(http.User), ct);
                http.Response.Headers.CacheControl = "no-store";
                return TypedResults.File(conteudo, tipo);
            })
            .RequireAuthorization(Permissoes.EspelhoProprio)
            .WithSummary("Selfie da marcação (própria ou de quem você vê o espelho). Cada abertura fica registrada");
        mar.MapGet("/configuracao-selfie", async (SelfieCasosDeUso uc, CancellationToken ct) => TypedResults.Ok(await uc.ConfiguracaoAsync(ct)))
            .RequireAuthorization(Permissoes.EspelhoProprio)
            .WithSummary("Modo da selfie (Desligada, Opcional, Obrigatoria), retenção e se o servidor tem a chave de cifra");
        mar.MapPut("/configuracao-selfie", async (ConfigurarSelfie cmd, SelfieCasosDeUso uc, CancellationToken ct) =>
                TypedResults.Ok(await uc.ConfigurarAsync(cmd, ct)))
            .RequireAuthorization(Permissoes.EmpresaConfigurar)
            .WithSummary("Liga a selfie no app (opcional ou obrigatória) e define a retenção (30 a 1825 dias)");
        mar.MapGet("/cadeia/{colaboradorId:guid}", async (Guid colaboradorId, MarcacaoCasosDeUso uc, CancellationToken ct) =>
                TypedResults.Ok(await uc.VerificarCadeiaAsync(colaboradorId, ct)))
            .RequireAuthorization(Permissoes.AuditoriaLer)
            .WithSummary("Recalcula a cadeia de hashes e aponta o primeiro elo adulterado");
        return api;
    }
}
