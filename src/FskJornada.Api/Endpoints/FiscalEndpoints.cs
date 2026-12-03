using FskJornada.Application.Fiscal;
using FskJornada.Domain.Core;

namespace FskJornada.Api.Endpoints;

/// <summary>Arquivos da Portaria 671: AFD, AEJ (com .p7s) e o comprovante assinado de cada marcação.</summary>
public static class FiscalEndpoints
{
    public static RouteGroupBuilder MapFiscal(this RouteGroupBuilder api)
    {
        var f = api.MapGroup("/fiscal").WithTags("Fiscal (Portaria 671)").RequireAuthorization(Permissoes.PeriodoFechar);
        f.MapGet("/situacao", async (FiscalCasosDeUso uc, CancellationToken ct) => TypedResults.Ok(await uc.SituacaoAsync(ct)))
            .WithSummary("Certificado de assinatura, registro no INPI e o que falta para os arquivos valerem na fiscalização");
        f.MapGet("/afd", async (DateOnly de, DateOnly ate, FiscalCasosDeUso uc, CancellationToken ct) =>
            {
                var a = await uc.AfdAsync(de, ate, ct);
                return TypedResults.File(a.Conteudo, a.ContentType, a.Nome);
            })
            .WithSummary("AFD do REP-P (leiaute 004) entre as datas, em .zip com o .txt e a assinatura .p7s (CAdES)");
        f.MapGet("/aej", async (string? competencia, FiscalCasosDeUso uc, CancellationToken ct) =>
            {
                var a = await uc.AejAsync(competencia, ct);
                return TypedResults.File(a.Conteudo, a.ContentType, a.Nome);
            })
            .WithSummary("AEJ da competência (leiaute 002), em .zip com o .txt e a assinatura .p7s (CAdES)");

        api.MapGet("/marcacoes/{id:guid}/comprovante.pdf", async (Guid id, FiscalCasosDeUso uc, HttpContext http, CancellationToken ct) =>
            {
                var a = await uc.ComprovanteAsync(id, EspelhoEndpoints.Escopo(http.User), ct);
                return TypedResults.File(a.Conteudo, a.ContentType, a.Nome);
            })
            .WithTags("Fiscal (Portaria 671)").RequireAuthorization(Permissoes.EspelhoProprio)
            .WithSummary("Comprovante de Registro de Ponto do Trabalhador em PDF assinado (PAdES)");
        return api;
    }
}
