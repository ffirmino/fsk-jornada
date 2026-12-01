using FskJornada.Application.Abstracoes;
using FskJornada.Application.Administracao;
using FskJornada.Application.Ponto;
using FskJornada.Application.Rotinas;
using FskJornada.Domain.Core;

namespace FskJornada.Api.Endpoints;

public sealed record DescartarProposta(string? Motivo);

public static class AdministracaoEndpoints
{
    public static RouteGroupBuilder MapAdministracao(this RouteGroupBuilder api)
    {
        var g = api.MapGroup("/admin").WithTags("Administração do sistema").RequireAuthorization(Permissoes.SistemaAdministrar);

        g.MapGet("/tabelas", async (TabelasLegaisCasosDeUso uc, CancellationToken ct) => TypedResults.Ok(await uc.PainelAsync(ct)))
            .WithSummary("Vigências, propostas e alertas das tabelas legais");
        g.MapPost("/tabelas/propostas", async (NovaProposta p, TabelasLegaisCasosDeUso uc, CancellationToken ct) =>
                TypedResults.Ok(await uc.ProporAsync(p, ct)))
            .WithSummary("Cadastro manual: vira proposta, conferida antes de aplicar");
        g.MapGet("/tabelas/propostas/{id:guid}/conferencia", async (Guid id, TabelasLegaisCasosDeUso uc, CancellationToken ct) =>
                TypedResults.Ok(await uc.ConferenciaAsync(id, ct)))
            .WithSummary("Casos de conferência: valores com a tabela vigente e com a proposta");
        g.MapPost("/tabelas/propostas/{id:guid}/aplicar", async (Guid id, TabelasLegaisCasosDeUso uc, CancellationToken ct) =>
            TypedResults.Ok(await uc.AplicarAsync(id, ct)));
        g.MapPost("/tabelas/propostas/{id:guid}/descartar", async (Guid id, DescartarProposta d, TabelasLegaisCasosDeUso uc, CancellationToken ct) =>
            TypedResults.Ok(await uc.DescartarAsync(id, d.Motivo, ct)));
        g.MapGet("/tabelas/exportar", async (TabelasLegaisCasosDeUso uc, CancellationToken ct) => TypedResults.Ok(await uc.ExportarAsync(ct)))
            .WithSummary("Arquivo no formato da fonte externa, para publicar");
        g.MapPost("/tabelas/buscar-fonte", async (RotinaTabelasLegais r, CancellationToken ct) =>
            {
                var (criadas, erros) = await r.ExecutarAsync(ct);
                return TypedResults.Ok(new { criadas, erros });
            })
            .WithSummary("Lê a fonte externa agora (em vez de esperar a rotina das 6h)");

        g.MapGet("/rotinas", (IPainelRotinas p) => TypedResults.Ok(p.Listar()));
        g.MapPost("/rotinas/{id}/executar", (string id, IPainelRotinas p) =>
        {
            p.Executar(id);
            return TypedResults.Accepted((string?)null);
        });

        api.MapGet("/periodos/integridade", async (PeriodoCasosDeUso uc, CancellationToken ct) => TypedResults.Ok(await uc.IntegridadeAsync(ct)))
            .WithTags("Períodos e fechamento").RequireAuthorization(Permissoes.PeriodoFechar)
            .WithSummary("Última verificação diária da cadeia de marcações da empresa");
        return api;
    }
}
