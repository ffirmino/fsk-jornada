using FskJornada.Application.Ponto;
using FskJornada.Domain.Comum;
using FskJornada.Domain.Core;
using FskJornada.Domain.Ponto;

namespace FskJornada.Api.Endpoints;

public sealed record DecisaoAtestado(string? Comentario);
public sealed record ConfigurarAtestados(bool ValidarComIa);

public static class AtestadoEndpoints
{
    public static RouteGroupBuilder MapAtestadosEAceites(this RouteGroupBuilder api)
    {
        var at = api.MapGroup("/atestados").WithTags("Atestados");

        at.MapPost("/", async (HttpRequest req, AtestadoCasosDeUso uc, HttpContext http, CancellationToken ct) =>
            {
                if (!req.HasFormContentType) throw new DomainException("Envie como multipart/form-data.", "formato_invalido");
                var form = await req.ReadFormAsync(ct);
                var arquivo = form.Files.GetFile("arquivo") ?? throw new DomainException("Anexe o atestado (PDF, JPG ou PNG).", "sem_arquivo");
                var cmd = new EnviarAtestado(
                    Enum.TryParse<TipoAtestado>(form["tipo"], true, out var tipo) ? tipo : 0,
                    Data(form["inicio"], "início"), Data(form["fim"].ToString() is { Length: > 0 } f ? f : form["inicio"].ToString(), "fim"),
                    Hora(form["horaInicio"]), Hora(form["horaFim"]),
                    Texto(form["medicoNome"]), Texto(form["crm"]), Texto(form["observacao"]),
                    Guid.TryParse(form["colaboradorId"], out var cid) ? cid : null);
                await using var s = arquivo.OpenReadStream();
                var r = await uc.EnviarAsync(cmd, s, arquivo.FileName, arquivo.Length, EspelhoEndpoints.AcessoDe(http.User), ct);
                return TypedResults.Created($"/api/v1/atestados/{r.Id}", r);
            })
            .RequireAuthorization(Permissoes.AjusteSolicitar)
            .DisableAntiforgery()
            .WithMetadata(new Microsoft.AspNetCore.Mvc.RequestSizeLimitAttribute(6 * 1024 * 1024))
            .WithSummary("Envia atestado: multipart com tipo (Afastamento|Comparecimento), inicio, fim, horaInicio/horaFim, medicoNome, crm, observacao e o arquivo");

        at.MapGet("/", async (CaixaAtestados? caixa, StatusAtestado? status, Guid? colaboradorId, AtestadoCasosDeUso uc, HttpContext http, CancellationToken ct) =>
                TypedResults.Ok(await uc.ListarAsync(caixa ?? CaixaAtestados.Meus, status, colaboradorId, EspelhoEndpoints.AcessoDe(http.User), ct)))
            .RequireAuthorization(Permissoes.AjusteSolicitar)
            .WithSummary("Caixas: Meus, Pendentes (RH) ou Todos (RH). Coordenador não vê atestado de ninguém (dado de saúde)");

        at.MapGet("/configuracao", async (AtestadoCasosDeUso uc, CancellationToken ct) => TypedResults.Ok(await uc.ConfiguracaoAsync(ct)))
            .RequireAuthorization(Permissoes.AjusteSolicitar).WithSummary("Leitura por IA ligada na empresa e disponível na instalação");

        at.MapPut("/configuracao", async (ConfigurarAtestados c, AtestadoCasosDeUso uc, CancellationToken ct) =>
                TypedResults.Ok(await uc.ConfigurarAsync(c.ValidarComIa, ct)))
            .RequireAuthorization(Permissoes.AjusteHomologar).WithSummary("RH liga/desliga a leitura dos atestados pela IA");

        at.MapGet("/{id:guid}", async (Guid id, AtestadoCasosDeUso uc, HttpContext http, CancellationToken ct) =>
                TypedResults.Ok(await uc.ObterAsync(id, EspelhoEndpoints.AcessoDe(http.User), ct)))
            .RequireAuthorization(Permissoes.AjusteSolicitar).WithSummary("Atestado com a análise da IA");

        at.MapGet("/{id:guid}/arquivo", async (Guid id, AtestadoCasosDeUso uc, HttpContext http, CancellationToken ct) =>
            {
                var (s, tipo, nome) = await uc.BaixarArquivoAsync(id, EspelhoEndpoints.AcessoDe(http.User), ct);
                return TypedResults.File(s, tipo, nome);
            })
            .RequireAuthorization(Permissoes.AjusteSolicitar).WithSummary("Baixa o arquivo do atestado");

        at.MapPost("/{id:guid}/cancelar", async (Guid id, AtestadoCasosDeUso uc, HttpContext http, CancellationToken ct) =>
                TypedResults.Ok(await uc.CancelarAsync(id, EspelhoEndpoints.AcessoDe(http.User), ct)))
            .RequireAuthorization(Permissoes.AjusteSolicitar).WithSummary("Quem enviou cancela enquanto pendente");

        at.MapPost("/{id:guid}/aceitar", async (Guid id, DecisaoAtestado? d, AtestadoCasosDeUso uc, HttpContext http, CancellationToken ct) =>
                TypedResults.Ok(await uc.AceitarAsync(id, d?.Comentario, EspelhoEndpoints.AcessoDe(http.User), ct)))
            .RequireAuthorization(Permissoes.AjusteHomologar).WithSummary("RH aceita: abono homologado em cada dia (ou nas horas), com o arquivo anexado");

        at.MapPost("/{id:guid}/recusar", async (Guid id, DecisaoAtestado d, AtestadoCasosDeUso uc, HttpContext http, CancellationToken ct) =>
                TypedResults.Ok(await uc.RecusarAsync(id, d.Comentario, EspelhoEndpoints.AcessoDe(http.User), ct)))
            .RequireAuthorization(Permissoes.AjusteHomologar).WithSummary("RH recusa (motivo obrigatório)");

        at.MapPost("/{id:guid}/reavaliar", async (Guid id, AtestadoCasosDeUso uc, HttpContext http, CancellationToken ct) =>
                TypedResults.Ok(await uc.ReavaliarAsync(id, EspelhoEndpoints.AcessoDe(http.User), ct)))
            .RequireAuthorization(Permissoes.AjusteHomologar).WithSummary("Pede nova leitura pela IA");

        var ac = api.MapGroup("/aceites").WithTags("Aceite do espelho");

        ac.MapGet("/pendentes", async (AceiteCasosDeUso uc, CancellationToken ct) => TypedResults.Ok(await uc.PendentesAsync(ct)))
            .RequireAuthorization(Permissoes.EspelhoProprio).WithSummary("Fechamentos que esperam o meu aceite");

        ac.MapGet("/{competencia}", async (string competencia, AceiteCasosDeUso uc, CancellationToken ct) =>
                await uc.MeuAsync(competencia, ct) is { } r ? Results.Ok(r) : Results.NoContent())
            .RequireAuthorization(Permissoes.EspelhoProprio).WithSummary("Meu aceite da competência (204 se o período não está fechado)");

        ac.MapPost("/{competencia}", async (string competencia, ResponderAceite cmd, AceiteCasosDeUso uc, CancellationToken ct) =>
                TypedResults.Ok(await uc.ResponderAsync(competencia, cmd, ct)))
            .RequireAuthorization(Permissoes.EspelhoProprio).WithSummary("Aceito ou Contestado (motivo obrigatório); origem Portal ou Android");

        api.MapGet("/periodos/{competencia}/aceites", async (string competencia, AceiteCasosDeUso uc, CancellationToken ct) =>
                TypedResults.Ok(await uc.DoPeriodoAsync(competencia, ct)))
            .WithTags("Períodos e fechamento")
            .RequireAuthorization(Permissoes.PeriodoFechar).WithSummary("Quem aceitou, contestou ou não respondeu o fechamento vigente");

        return api;
    }

    private static DateOnly Data(string? s, string campo) =>
        DateOnly.TryParseExact(s, "yyyy-MM-dd", out var d) ? d : throw new DomainException($"Data de {campo} inválida (AAAA-MM-DD).", "data_invalida");

    private static TimeOnly? Hora(string? s) =>
        string.IsNullOrWhiteSpace(s) ? null
        : TimeOnly.TryParse(s, System.Globalization.CultureInfo.InvariantCulture, out var t) ? t
        : throw new DomainException("Horário inválido (HH:MM).", "hora_invalida");

    private static string? Texto(string? s) => string.IsNullOrWhiteSpace(s) ? null : s.Trim();
}
