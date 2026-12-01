using FskJornada.Application.Ponto;
using FskJornada.Domain.Core;
using FskJornada.Domain.Ponto;

namespace FskJornada.Api.Endpoints;

public sealed record DecisaoAjuste(string? Comentario);
public sealed record LoteAjustes(IReadOnlyList<Guid> Ids, string? Comentario);
public sealed record AtivoMotivo(bool Ativo);
public sealed record ReabrirPeriodo(string? Motivo);

public static class AjusteEndpoints
{
    public static RouteGroupBuilder MapAjustesEPeriodos(this RouteGroupBuilder api)
    {
        var aj = api.MapGroup("/ajustes").WithTags("Ajustes de ponto");

        aj.MapPost("/", async (SolicitarAjuste cmd, AjusteCasosDeUso uc, HttpContext http, CancellationToken ct) =>
            {
                var r = await uc.SolicitarAsync(cmd, EspelhoEndpoints.AcessoDe(http.User), ct);
                return TypedResults.Created($"/api/v1/ajustes/{r.Id}", r);
            })
            .RequireAuthorization(Permissoes.AjusteSolicitar)
            .WithSummary("Solicita ajuste (incluir, desconsiderar ou abonar). RH informando colaboradorId de outra pessoa lança já homologado");

        aj.MapGet("/", async (CaixaAjustes? caixa, StatusAjuste? status, string? competencia, Guid? colaboradorId,
                AjusteCasosDeUso uc, HttpContext http, CancellationToken ct) =>
                TypedResults.Ok(await uc.ListarAsync(caixa ?? CaixaAjustes.Meus, status, competencia, colaboradorId, EspelhoEndpoints.AcessoDe(http.User), ct)))
            .RequireAuthorization(Permissoes.AjusteSolicitar)
            .WithSummary("Caixas: Meus, Aprovar (gestor), Homologar (RH) ou Todos (no escopo do usuário)");

        aj.MapGet("/{id:guid}", async (Guid id, AjusteCasosDeUso uc, HttpContext http, CancellationToken ct) =>
                TypedResults.Ok(await uc.ObterAsync(id, EspelhoEndpoints.AcessoDe(http.User), ct)))
            .RequireAuthorization(Permissoes.AjusteSolicitar)
            .WithSummary("Ajuste com o histórico do workflow");

        aj.MapPost("/{id:guid}/cancelar", async (Guid id, AjusteCasosDeUso uc, HttpContext http, CancellationToken ct) =>
                TypedResults.Ok(await uc.CancelarAsync(id, EspelhoEndpoints.AcessoDe(http.User), ct)))
            .RequireAuthorization(Permissoes.AjusteSolicitar).WithSummary("Autor cancela enquanto pendente");

        aj.MapPost("/{id:guid}/aprovar", async (Guid id, DecisaoAjuste? d, AjusteCasosDeUso uc, HttpContext http, CancellationToken ct) =>
                TypedResults.Ok(await uc.AprovarAsync(id, d?.Comentario, EspelhoEndpoints.AcessoDe(http.User), ct)))
            .RequireAuthorization(Permissoes.AjusteAprovar).WithSummary("Gestor aprova (RH aprovando já homologa)");

        aj.MapPost("/{id:guid}/rejeitar", async (Guid id, DecisaoAjuste d, AjusteCasosDeUso uc, HttpContext http, CancellationToken ct) =>
                TypedResults.Ok(await uc.RejeitarAsync(id, d.Comentario, EspelhoEndpoints.AcessoDe(http.User), ct)))
            .RequireAuthorization(Permissoes.AjusteAprovar).WithSummary("Comentário obrigatório");

        aj.MapPost("/{id:guid}/homologar", async (Guid id, DecisaoAjuste? d, AjusteCasosDeUso uc, HttpContext http, CancellationToken ct) =>
                TypedResults.Ok(await uc.HomologarAsync(id, d?.Comentario, EspelhoEndpoints.AcessoDe(http.User), ct)))
            .RequireAuthorization(Permissoes.AjusteHomologar).WithSummary("RH homologa um ajuste aprovado");

        aj.MapPost("/lote/aprovar", async (LoteAjustes l, AjusteCasosDeUso uc, HttpContext http, CancellationToken ct) =>
                TypedResults.Ok(await uc.LoteAsync(l.Ids, false, l.Comentario, EspelhoEndpoints.AcessoDe(http.User), ct)))
            .RequireAuthorization(Permissoes.AjusteAprovar).WithSummary("Aprova vários; resposta por item");

        aj.MapPost("/lote/homologar", async (LoteAjustes l, AjusteCasosDeUso uc, HttpContext http, CancellationToken ct) =>
                TypedResults.Ok(await uc.LoteAsync(l.Ids, true, l.Comentario, EspelhoEndpoints.AcessoDe(http.User), ct)))
            .RequireAuthorization(Permissoes.AjusteHomologar).WithSummary("Homologa vários; resposta por item");

        aj.MapPost("/{id:guid}/anexo", async (Guid id, IFormFile arquivo, AjusteCasosDeUso uc, HttpContext http, CancellationToken ct) =>
            {
                await using var s = arquivo.OpenReadStream();
                return TypedResults.Ok(await uc.AnexarAsync(id, s, arquivo.FileName, arquivo.Length, EspelhoEndpoints.AcessoDe(http.User), ct));
            })
            .RequireAuthorization(Permissoes.AjusteSolicitar)
            .DisableAntiforgery() // API com JWT no cabeçalho: sem cookie de autenticação, não há CSRF
            .WithMetadata(new Microsoft.AspNetCore.Mvc.RequestSizeLimitAttribute(6 * 1024 * 1024))
            .WithSummary("Anexo (PDF, JPG ou PNG até 5 MB), campo 'arquivo' em multipart/form-data");

        aj.MapGet("/{id:guid}/anexo", async (Guid id, AjusteCasosDeUso uc, HttpContext http, CancellationToken ct) =>
            {
                var (s, tipo, nome) = await uc.BaixarAnexoAsync(id, EspelhoEndpoints.AcessoDe(http.User), ct);
                return TypedResults.File(s, tipo, nome);
            })
            .RequireAuthorization(Permissoes.AjusteSolicitar).WithSummary("Baixa o anexo");

        var mo = api.MapGroup("/motivos-ajuste").WithTags("Ajustes de ponto");
        mo.MapGet("/", async (bool? inativos, AjusteCasosDeUso uc, CancellationToken ct) =>
                TypedResults.Ok(await uc.MotivosAsync(inativos == true, ct)))
            .RequireAuthorization(Permissoes.AjusteSolicitar);
        mo.MapPost("/", async (SalvarMotivoAjuste cmd, AjusteCasosDeUso uc, CancellationToken ct) =>
                TypedResults.Ok(await uc.SalvarMotivoAsync(null, cmd, ct)))
            .RequireAuthorization(Permissoes.CadastrosGerenciar);
        mo.MapPut("/{id:guid}", async (Guid id, SalvarMotivoAjuste cmd, AjusteCasosDeUso uc, CancellationToken ct) =>
                TypedResults.Ok(await uc.SalvarMotivoAsync(id, cmd, ct)))
            .RequireAuthorization(Permissoes.CadastrosGerenciar);
        mo.MapPut("/{id:guid}/ativo", async (Guid id, AtivoMotivo a, AjusteCasosDeUso uc, CancellationToken ct) =>
                TypedResults.Ok(await uc.AtivarMotivoAsync(id, a.Ativo, ct)))
            .RequireAuthorization(Permissoes.CadastrosGerenciar);

        var pe = api.MapGroup("/periodos").WithTags("Períodos e fechamento").RequireAuthorization(Permissoes.PeriodoFechar);
        pe.MapGet("/", async (PeriodoCasosDeUso uc, CancellationToken ct) => TypedResults.Ok(await uc.ListarAsync(ct)))
            .WithSummary("Últimas 12 competências com status e ajustes em aberto");
        pe.MapGet("/configuracao", async (PeriodoCasosDeUso uc, CancellationToken ct) => TypedResults.Ok(await uc.ConfiguracaoAsync(ct)));
        pe.MapPut("/configuracao", async (SalvarConfiguracaoApuracao cmd, PeriodoCasosDeUso uc, CancellationToken ct) =>
                TypedResults.Ok(await uc.SalvarConfiguracaoAsync(cmd, ct)))
            .WithSummary("Dia de início do período (1 a 28) e se o RH homologa item a item");
        pe.MapGet("/{competencia}/pendencias", async (string competencia, PeriodoCasosDeUso uc, HttpContext http, CancellationToken ct) =>
                TypedResults.Ok(await uc.PendenciasAsync(competencia, EspelhoEndpoints.AcessoDe(http.User), ct)))
            .WithSummary("Ajustes em aberto, dias com marcação ímpar e o que impede o fechamento");
        pe.MapPost("/{competencia}/iniciar-fechamento", async (string competencia, PeriodoCasosDeUso uc, CancellationToken ct) =>
                TypedResults.Ok(await uc.IniciarFechamentoAsync(competencia, ct)))
            .WithSummary("Bloqueia novas solicitações do período");
        pe.MapPost("/{competencia}/fechar", async (string competencia, PeriodoCasosDeUso uc, HttpContext http, CancellationToken ct) =>
                TypedResults.Ok(await uc.FecharAsync(competencia, EspelhoEndpoints.AcessoDe(http.User), ct)))
            .WithSummary("Homologa em lote os aprovados, grava a foto do espelho de cada pessoa e o hash do fechamento");
        pe.MapPost("/{competencia}/reabrir", async (string competencia, ReabrirPeriodo r, PeriodoCasosDeUso uc, CancellationToken ct) =>
                TypedResults.Ok(await uc.ReabrirAsync(competencia, r.Motivo, ct)))
            .WithSummary("Motivo obrigatório; as fotos anteriores ficam guardadas");
        return api;
    }
}
