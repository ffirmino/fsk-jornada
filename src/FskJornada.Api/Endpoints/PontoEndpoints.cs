using FskJornada.Application.Autenticacao;
using FskJornada.Application.Convites;
using FskJornada.Application.Ponto;
using FskJornada.Domain.Core;

namespace FskJornada.Api.Endpoints;

public sealed record AceitarConviteRequest(string Senha, bool UsarCookie = false);

public static class PontoEndpoints
{
    public static RouteGroupBuilder MapJornadasEFeriados(this RouteGroupBuilder api)
    {
        var jor = api.MapGroup("/jornadas").WithTags("Jornadas");
        jor.MapGet("/", async (JornadaCasosDeUso uc, CancellationToken ct) => TypedResults.Ok(await uc.ListarAsync(ct)))
           .RequireAuthorization(Permissoes.CadastrosLer);
        jor.MapPost("/", async (SalvarJornada cmd, JornadaCasosDeUso uc, CancellationToken ct) =>
            {
                var j = await uc.CriarAsync(cmd, ct);
                return TypedResults.Created($"/api/v1/jornadas/{j.Id}", j);
            })
           .RequireAuthorization(Permissoes.CadastrosGerenciar)
           .WithSummary("Cria jornada semanal; valida 44h/semana, 10h/dia, intervalo e tolerâncias da CLT");
        jor.MapPut("/{id:guid}", async (Guid id, SalvarJornada cmd, JornadaCasosDeUso uc, CancellationToken ct) =>
            TypedResults.Ok(await uc.AtualizarAsync(id, cmd, ct)))
           .RequireAuthorization(Permissoes.CadastrosGerenciar);
        jor.MapPut("/{id:guid}/ativo", async (Guid id, AtivoRequest req, JornadaCasosDeUso uc, CancellationToken ct) =>
            {
                await uc.DefinirAtivaAsync(id, req.Ativo, ct);
                return TypedResults.NoContent();
            })
           .RequireAuthorization(Permissoes.CadastrosGerenciar);

        var fer = api.MapGroup("/feriados").WithTags("Feriados");
        fer.MapGet("/", async (int? ano, Guid? estabelecimentoId, FeriadoCasosDeUso uc, CancellationToken ct) =>
                TypedResults.Ok(await uc.ListarAsync(ano ?? DateTime.Today.Year, estabelecimentoId, ct)))
           .RequireAuthorization(Permissoes.CadastrosLer)
           .WithSummary("Nacionais do ano (calculados) + estaduais, municipais e da empresa");
        fer.MapPost("/", async (SalvarFeriado cmd, FeriadoCasosDeUso uc, CancellationToken ct) =>
            {
                var f = await uc.CriarAsync(cmd, ct);
                return TypedResults.Created($"/api/v1/feriados/{f.Id}", f);
            })
           .RequireAuthorization(Permissoes.CadastrosGerenciar);
        fer.MapPut("/{id:guid}", async (Guid id, SalvarFeriado cmd, FeriadoCasosDeUso uc, CancellationToken ct) =>
            TypedResults.Ok(await uc.AtualizarAsync(id, cmd, ct)))
           .RequireAuthorization(Permissoes.CadastrosGerenciar);
        fer.MapDelete("/{id:guid}", async (Guid id, FeriadoCasosDeUso uc, CancellationToken ct) =>
            {
                await uc.ExcluirAsync(id, ct);
                return TypedResults.NoContent();
            })
           .RequireAuthorization(Permissoes.CadastrosGerenciar);
        return api;
    }

    public static RouteGroupBuilder MapConvites(this RouteGroupBuilder api)
    {
        var adm = api.MapGroup("/usuarios/convites").WithTags("Usuários").RequireAuthorization(Permissoes.UsuariosGerenciar);
        adm.MapGet("/", async (ConviteCasosDeUso uc, CancellationToken ct) => TypedResults.Ok(await uc.ListarPendentesAsync(ct)));
        adm.MapPost("/", async (Convidar cmd, ConviteCasosDeUso uc, CancellationToken ct) => TypedResults.Ok(await uc.ConvidarAsync(cmd, ct)))
           .WithSummary("Convida por e-mail; se a pessoa já tem conta em outra empresa, libera o acesso na hora");
        adm.MapPost("/{id:guid}/reenviar", async (Guid id, ConviteCasosDeUso uc, CancellationToken ct) => TypedResults.Ok(await uc.ReenviarAsync(id, ct)));
        adm.MapDelete("/{id:guid}", async (Guid id, ConviteCasosDeUso uc, CancellationToken ct) =>
            {
                await uc.CancelarAsync(id, ct);
                return TypedResults.NoContent();
            });

        var pub = api.MapGroup("/convites").WithTags("Convites").AllowAnonymous();
        pub.MapGet("/{token}", async (string token, ConviteCasosDeUso uc, CancellationToken ct) => TypedResults.Ok(await uc.ObterPublicoAsync(token, ct)))
           .RequireRateLimiting("login")
           .WithSummary("Dados do convite para a página pública");
        pub.MapPost("/{token}/aceitar", async (string token, AceitarConviteRequest req, ConviteCasosDeUso convites,
                AutenticacaoCasosDeUso auth, HttpContext http, CancellationToken ct) =>
            {
                var (email, tenantId) = await convites.AceitarAsync(token, req.Senha, ct);
                var sessao = await auth.LoginAsync(new Login(email, req.Senha, tenantId), ct);
                return AutenticacaoEndpoints.Responder(http, sessao, req.UsarCookie);
            })
           .RequireRateLimiting("login")
           .WithSummary("Cria a conta com a senha escolhida e já entra");
        return api;
    }
}
