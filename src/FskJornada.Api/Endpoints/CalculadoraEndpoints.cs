using FskJornada.Application.Calculadoras;
using FskJornada.Calculo.Tributario;
using FskJornada.Domain.Core;

namespace FskJornada.Api.Endpoints;

public static class CalculadoraEndpoints
{
    public static RouteGroupBuilder MapCalculadoras(this RouteGroupBuilder api)
    {
        var g = api.MapGroup("/calculadoras").WithTags("Calculadoras").RequireAuthorization(Permissoes.Calculadoras);

        g.MapPost("/pj", async (EntradaPj entrada, DateOnly? data, CalculadoraCasosDeUso uc, CancellationToken ct) =>
                TypedResults.Ok(await uc.SimularPjAsync(entrada, data, ct)))
            .WithSummary("PJ no Simples (Anexo III/V com Fator R): DAS, INSS e IRRF do pró-labore, dividendos e pró-labore ideal, com memória de cálculo");

        g.MapGet("/tabelas", async (DateOnly? data, CalculadoraCasosDeUso uc, CancellationToken ct) =>
                TypedResults.Ok(await uc.TabelasAsync(data, ct)))
            .WithSummary("Tabelas legais vigentes na data (padrão: hoje) com a fonte de cada uma");
        return api;
    }
}
