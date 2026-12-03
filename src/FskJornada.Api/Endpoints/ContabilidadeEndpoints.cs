using FskJornada.Application.Contabilidade;
using FskJornada.Domain.Core;

namespace FskJornada.Api.Endpoints;

/// <summary>Envio do mês para a contabilidade (RH) e o link público do escritório.</summary>
public static class ContabilidadeEndpoints
{
    public sealed record PedidoEnvio(string Competencia);

    public static RouteGroupBuilder MapContabilidade(this RouteGroupBuilder api)
    {
        var c = api.MapGroup("/contabilidade").WithTags("Contabilidade").RequireAuthorization(Permissoes.PeriodoFechar);
        c.MapGet("/configuracao", async (ContabilidadeCasosDeUso uc, CancellationToken ct) => TypedResults.Ok(await uc.ConfiguracaoAsync(ct)));
        c.MapPut("/configuracao", async (SalvarConfiguracaoContabilidade cmd, ContabilidadeCasosDeUso uc, CancellationToken ct) =>
            TypedResults.Ok(await uc.ConfigurarAsync(cmd, ct)))
            .WithSummary("Escritório, e-mails, sistema de folha (Genérico ou Domínio), rubricas, envio automático no fechamento");
        c.MapGet("/envios", async (ContabilidadeCasosDeUso uc, CancellationToken ct) => TypedResults.Ok(await uc.ListarAsync(ct)));
        c.MapPost("/envios", async (PedidoEnvio p, ContabilidadeCasosDeUso uc, CancellationToken ct) =>
            TypedResults.Ok(await uc.EnviarAsync(p.Competencia, ct)))
            .WithSummary("Gera o pacote de um mês fechado e manda o link aos e-mails da contabilidade");
        c.MapPost("/envios/{id:guid}/reenviar", async (Guid id, ContabilidadeCasosDeUso uc, CancellationToken ct) =>
            TypedResults.Ok(await uc.ReenviarAsync(id, ct)))
            .WithSummary("Novo link (o anterior para de valer) e o e-mail de novo; a resposta traz o link");
        c.MapPost("/envios/{id:guid}/revogar", async (Guid id, ContabilidadeCasosDeUso uc, CancellationToken ct) =>
            TypedResults.Ok(await uc.RevogarAsync(id, ct)));
        c.MapGet("/envios/{id:guid}/downloads", async (Guid id, ContabilidadeCasosDeUso uc, CancellationToken ct) =>
            TypedResults.Ok(await uc.DownloadsAsync(id, ct)));
        c.MapGet("/envios/{id:guid}/pacote", async (Guid id, ContabilidadeCasosDeUso uc, CancellationToken ct) =>
        {
            var (s, nome) = await uc.BaixarAsync(id, ct);
            return TypedResults.File(s, "application/zip", nome);
        });

        var pub = api.MapGroup("/pacotes").WithTags("Contabilidade (link público)").AllowAnonymous().RequireRateLimiting("login");
        pub.MapGet("/", async (string token, ContabilidadeCasosDeUso uc, CancellationToken ct) => TypedResults.Ok(await uc.PublicoAsync(token, ct)))
            .WithSummary("O que tem no pacote (sem login, pelo token do e-mail)");
        pub.MapGet("/download", async (string token, ContabilidadeCasosDeUso uc, HttpContext http, CancellationToken ct) =>
        {
            var (s, nome) = await uc.DownloadPublicoAsync(token, http.Connection.RemoteIpAddress?.ToString(), http.Request.Headers.UserAgent.ToString(), ct);
            return TypedResults.File(s, "application/zip", nome);
        }).WithSummary("Baixa o .zip; cada download fica registrado");
        pub.MapPost("/confirmar", async (ConfirmarRecebimento cmd, ContabilidadeCasosDeUso uc, CancellationToken ct) =>
            TypedResults.Ok(await uc.ConfirmarAsync(cmd, ct)))
            .WithSummary("O escritório confirma que recebeu");
        return api;
    }
}
