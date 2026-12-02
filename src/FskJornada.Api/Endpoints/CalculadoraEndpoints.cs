using FskJornada.Application.Calculadoras;
using FskJornada.Calculo.Tributario;
using FskJornada.Domain.Calculo;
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

        g.MapPost("/clt", async (EntradaClt entrada, DateOnly? data, CalculadoraCasosDeUso uc, CancellationToken ct) =>
                TypedResults.Ok(await uc.SimularCltAsync(entrada, data, ct)))
            .WithSummary("CLT: bruto com horas extras, INSS, IRRF, líquido, custo da empresa por regime e visão anual (férias, 13º, FGTS)");

        g.MapPost("/cooperado", async (EntradaCooperado entrada, DateOnly? data, CalculadoraCasosDeUso uc, CancellationToken ct) =>
                TypedResults.Ok(await uc.SimularCooperadoAsync(entrada, data, ct)))
            .WithSummary("Cooperado de cooperativa de trabalho: taxa, fundos, INSS de 20% até o teto e IRRF");

        g.MapPost("/comparativo", async (EntradaComparativo entrada, DateOnly? data, CalculadoraCasosDeUso uc, CancellationToken ct) =>
                TypedResults.Ok(await uc.CompararAsync(entrada, data, ct)))
            .WithSummary("CLT × PJ × Cooperado na mesma base anual, com o faturamento PJ e a produção equivalentes ao pacote CLT");

        g.MapGet("/simulacoes", async (TipoSimulacao? tipo, CalculadoraCasosDeUso uc, CancellationToken ct) =>
                TypedResults.Ok(await uc.ListarAsync(tipo, ct)))
            .WithSummary("Simulações salvas da pessoa logada");
        g.MapPost("/simulacoes", async (SalvarSimulacaoRequest r, CalculadoraCasosDeUso uc, CancellationToken ct) =>
                TypedResults.Ok(await uc.SalvarAsync(r, null, ct)))
            .WithSummary("Salva a entrada de uma simulação (o resultado é recalculado ao abrir)");
        g.MapPut("/simulacoes/{id:guid}", async (Guid id, SalvarSimulacaoRequest r, CalculadoraCasosDeUso uc, CancellationToken ct) =>
                TypedResults.Ok(await uc.SalvarAsync(r, id, ct)))
            .WithSummary("Atualiza nome e entrada de uma simulação salva");
        g.MapDelete("/simulacoes/{id:guid}", async (Guid id, CalculadoraCasosDeUso uc, CancellationToken ct) =>
            {
                await uc.ExcluirAsync(id, ct);
                return TypedResults.NoContent();
            })
            .WithSummary("Apaga uma simulação salva");

        g.MapGet("/tabelas", async (DateOnly? data, CalculadoraCasosDeUso uc, CancellationToken ct) =>
                TypedResults.Ok(await uc.TabelasAsync(data, ct)))
            .WithSummary("Tabelas legais vigentes na data (padrão: hoje) com a fonte de cada uma");
        return api;
    }
}
