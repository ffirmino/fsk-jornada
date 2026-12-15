using FskJornada.Application.Cadastros;
using FskJornada.Application.Estabelecimentos;
using FskJornada.Domain.Core;

namespace FskJornada.Api.Endpoints;

public sealed record AtivoRequest(bool Ativo);

public static class CadastrosEndpoints
{
    public static RouteGroupBuilder MapCadastros(this RouteGroupBuilder api)
    {
        // Empresa ativa
        var emp = api.MapGroup("/empresa").WithTags("Empresa");
        emp.MapGet("/", async (EmpresaCasosDeUso uc, CancellationToken ct) => TypedResults.Ok(await uc.ObterAsync(ct)))
           .RequireAuthorization(Permissoes.CadastrosLer);
        emp.MapPut("/", async (AtualizarEmpresa cmd, EmpresaCasosDeUso uc, CancellationToken ct) => TypedResults.Ok(await uc.AtualizarAsync(cmd, ct)))
           .RequireAuthorization(Permissoes.EmpresaConfigurar);
        emp.MapPut("/tema", async (DefinirTemaEmpresa cmd, EmpresaCasosDeUso uc, CancellationToken ct) => TypedResults.Ok(await uc.DefinirTemaAsync(cmd, ct)))
           .RequireAuthorization(Permissoes.EmpresaConfigurar)
           .WithSummary("Cores da empresa (hex). Nulo volta ao tema padrão");

        // Usuários e perfis
        var usu = api.MapGroup("/usuarios").WithTags("Usuários").RequireAuthorization(Permissoes.UsuariosGerenciar);
        usu.MapGet("/", async (UsuarioCasosDeUso uc, CancellationToken ct) => TypedResults.Ok(await uc.ListarAsync(ct)));
        usu.MapPost("/", async (CriarUsuario cmd, UsuarioCasosDeUso uc, CancellationToken ct) =>
            {
                var u = await uc.CriarAsync(cmd, ct);
                return TypedResults.Created($"/api/v1/usuarios/{u.Id}", u);
            });
        usu.MapPost("/{id:guid}/redefinir-senha", async (Guid id, Application.Autenticacao.RedefinicaoSenhaCasosDeUso uc, CancellationToken ct) =>
                TypedResults.Ok(await uc.GerarPeloAdministradorAsync(id, ct)))
           .WithSummary("Gera o link de senha nova (24 horas) para repassar à pessoa; também tenta enviar por e-mail");
        usu.MapPut("/{id:guid}/acesso", async (Guid id, AlterarAcesso cmd, UsuarioCasosDeUso uc, CancellationToken ct) =>
            TypedResults.Ok(await uc.AlterarAcessoAsync(id, cmd, ct)));
        usu.MapPut("/{id:guid}/ativo", async (Guid id, AtivoRequest req, UsuarioCasosDeUso uc, CancellationToken ct) =>
            {
                await uc.DefinirAtivoAsync(id, req.Ativo, ct);
                return TypedResults.NoContent();
            });

        // Equipes
        var eqp = api.MapGroup("/equipes").WithTags("Equipes");
        eqp.MapGet("/", async (EquipeCasosDeUso uc, CancellationToken ct) => TypedResults.Ok(await uc.ListarAsync(ct)))
           .RequireAuthorization(Permissoes.CadastrosLer);
        eqp.MapPost("/", async (SalvarEquipe cmd, EquipeCasosDeUso uc, CancellationToken ct) =>
            {
                var e = await uc.CriarAsync(cmd, ct);
                return TypedResults.Created($"/api/v1/equipes/{e.Id}", e);
            })
           .RequireAuthorization(Permissoes.CadastrosGerenciar);
        eqp.MapPut("/{id:guid}", async (Guid id, SalvarEquipe cmd, EquipeCasosDeUso uc, CancellationToken ct) =>
            TypedResults.Ok(await uc.AtualizarAsync(id, cmd, ct)))
           .RequireAuthorization(Permissoes.CadastrosGerenciar);
        eqp.MapPut("/{id:guid}/ativo", async (Guid id, AtivoRequest req, EquipeCasosDeUso uc, CancellationToken ct) =>
            {
                await uc.DefinirAtivaAsync(id, req.Ativo, ct);
                return TypedResults.NoContent();
            })
           .RequireAuthorization(Permissoes.CadastrosGerenciar);

        // Colaboradores
        var col = api.MapGroup("/colaboradores").WithTags("Colaboradores");
        col.MapGet("/", async (string? busca, Guid? equipeId, bool? ativo, ColaboradorCasosDeUso uc, CancellationToken ct) =>
            TypedResults.Ok(await uc.ListarAsync(busca, equipeId, ativo, ct)))
           .RequireAuthorization(Permissoes.CadastrosLer);
        col.MapGet("/{id:guid}", async Task<IResult> (Guid id, ColaboradorCasosDeUso uc, CancellationToken ct) =>
            await uc.ObterAsync(id, ct) is { } c ? TypedResults.Ok(c) : TypedResults.NotFound())
           .RequireAuthorization(Permissoes.CadastrosLer);
        col.MapPost("/", async (SalvarColaborador cmd, ColaboradorCasosDeUso uc, CancellationToken ct) =>
            {
                var c = await uc.CriarAsync(cmd, ct);
                return TypedResults.Created($"/api/v1/colaboradores/{c.Id}", c);
            })
           .RequireAuthorization(Permissoes.CadastrosGerenciar);
        col.MapPut("/{id:guid}", async (Guid id, SalvarColaborador cmd, ColaboradorCasosDeUso uc, CancellationToken ct) =>
            TypedResults.Ok(await uc.AtualizarAsync(id, cmd, ct)))
           .RequireAuthorization(Permissoes.CadastrosGerenciar);
        col.MapPost("/{id:guid}/desligar", async (Guid id, DesligarColaborador cmd, ColaboradorCasosDeUso uc, CancellationToken ct) =>
            TypedResults.Ok(await uc.DesligarAsync(id, cmd, ct)))
           .RequireAuthorization(Permissoes.CadastrosGerenciar);

        return api;
    }
}
