using FskJornada.Application.Estabelecimentos;
using FskJornada.Domain.Core;

namespace FskJornada.Api.Endpoints;

public static class EstabelecimentoEndpoints
{
    public static RouteGroupBuilder MapEstabelecimentos(this RouteGroupBuilder api)
    {
        var g = api.MapGroup("/estabelecimentos").WithTags("Estabelecimentos");

        g.MapGet("/", async (EstabelecimentoCasosDeUso uc, CancellationToken ct) =>
                TypedResults.Ok(await uc.ListarAsync(ct)))
         .RequireAuthorization(Permissoes.CadastrosLer)
         .WithSummary("Lista os estabelecimentos da empresa ativa");

        g.MapGet("/{id:guid}", async Task<IResult> (Guid id, EstabelecimentoCasosDeUso uc, CancellationToken ct) =>
                await uc.ObterAsync(id, ct) is { } dto ? TypedResults.Ok(dto) : TypedResults.NotFound())
         .RequireAuthorization(Permissoes.CadastrosLer)
         .WithName("ObterEstabelecimento")
         .WithSummary("Detalha um estabelecimento");

        g.MapPost("/", async (CriarEstabelecimento cmd, EstabelecimentoCasosDeUso uc, CancellationToken ct) =>
            {
                var dto = await uc.CriarAsync(cmd, ct);
                return TypedResults.CreatedAtRoute(dto, "ObterEstabelecimento", new { id = dto.Id });
            })
         .RequireAuthorization(Permissoes.CadastrosGerenciar)
         .WithSummary("Cria um estabelecimento (documento do empregador e cerca de geolocalização)");

        g.MapPut("/{id:guid}", async (Guid id, CriarEstabelecimento cmd, EstabelecimentoCasosDeUso uc, CancellationToken ct) =>
                TypedResults.Ok(await uc.AtualizarAsync(id, cmd, ct)))
         .RequireAuthorization(Permissoes.CadastrosGerenciar)
         .WithSummary("Atualiza nome, endereço e cerca");

        return api;
    }
}
