using System.Security.Claims;
using FskJornada.Api.Infra;
using FskJornada.Application.Ponto;
using FskJornada.Domain.Core;

namespace FskJornada.Api.Endpoints;

public static class EspelhoEndpoints
{
    public static RouteGroupBuilder MapEspelho(this RouteGroupBuilder api)
    {
        var g = api.MapGroup("/espelho").WithTags("Espelho de ponto");

        g.MapGet("/", async (string? competencia, Guid? colaboradorId, EspelhoCasosDeUso uc, HttpContext http, CancellationToken ct) =>
                TypedResults.Ok(await uc.ObterAsync(colaboradorId, competencia, Escopo(http.User), ct)))
            .RequireAuthorization(Permissoes.EspelhoProprio)
            .WithSummary("Espelho do mês (competência AAAA-MM; vazio = mês atual). Sem colaboradorId = o meu. " +
                         "Coordenador vê a árvore das equipes que gere; RH vê todos");

        g.MapGet("/equipe", async (string? competencia, EspelhoCasosDeUso uc, HttpContext http, CancellationToken ct) =>
                TypedResults.Ok(await uc.EquipeAsync(competencia, Escopo(http.User), ct)))
            .RequireAuthorization(Permissoes.EspelhoEquipe)
            .WithSummary("Totais do mês por colaborador visível: horas, HE, atrasos, faltas e inconsistências");
        return api;
    }

    public static EscopoEspelho Escopo(ClaimsPrincipal user) => AcessoDe(user).Escopo;

    public static Acesso AcessoDe(ClaimsPrincipal user) => Acesso.De(AutenticacaoExtensions.PerfisDo(user).ToList());
}
