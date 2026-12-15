using FskJornada.Application.Autenticacao;
using Microsoft.AspNetCore.Mvc;

namespace FskJornada.Api.Endpoints;

public sealed record LoginRequest(string Email, string Senha, Guid? TenantId = null, bool UsarCookie = false);
public sealed record RefreshRequest(string? RefreshToken = null);
public sealed record TrocarEmpresaRequest(Guid TenantId, string? RefreshToken = null);
public sealed record TemaPreferidoRequest(string? Tema);
public sealed record EsqueciSenhaRequest(string? Email);
public sealed record RedefinirSenhaRequest(string? Senha);

/// <summary>Refresh vem no corpo (extensão/app) ou em cookie HttpOnly (portal, com UsarCookie=true).</summary>
public sealed record SessaoResponse(
    string AccessToken, DateTimeOffset AccessExpiraEm, string? RefreshToken, DateTimeOffset RefreshExpiraEm,
    Guid TenantId, IReadOnlyList<EmpresaDisponivel> Empresas);

public static class AutenticacaoEndpoints
{
    public const string CookieRefresh = "fsk_refresh";
    private const string CaminhoCookie = "/api/v1/auth";

    public static RouteGroupBuilder MapAutenticacao(this RouteGroupBuilder api)
    {
        var g = api.MapGroup("/auth").WithTags("Autenticação");

        g.MapPost("/login", async (LoginRequest req, AutenticacaoCasosDeUso uc, HttpContext http, CancellationToken ct) =>
                Responder(http, await uc.LoginAsync(new Login(req.Email, req.Senha, req.TenantId), ct), req.UsarCookie))
         .AllowAnonymous().RequireRateLimiting("login")
         .WithSummary("Entra com e-mail e senha; escolhe a empresa (ou a primeira disponível)");

        // Esqueci minha senha: resposta igual para qualquer e-mail (não revela quem tem conta).
        g.MapPost("/esqueci-senha", async (EsqueciSenhaRequest req, RedefinicaoSenhaCasosDeUso uc, CancellationToken ct) =>
            {
                await uc.SolicitarAsync(req.Email, ct);
                return TypedResults.Accepted((string?)null, new { mensagem = "Se o e-mail estiver cadastrado, enviamos um link para criar uma senha nova." });
            })
         .AllowAnonymous().RequireRateLimiting("login")
         .WithSummary("Envia por e-mail o link de senha nova (1 hora, uso único)");

        g.MapGet("/redefinir-senha/{token}", async (string token, RedefinicaoSenhaCasosDeUso uc, CancellationToken ct) =>
                TypedResults.Ok(await uc.ObterAsync(token, ct)))
         .AllowAnonymous().RequireRateLimiting("login")
         .WithSummary("Dados do link de senha nova para a página pública");

        g.MapPost("/redefinir-senha/{token}", async (string token, RedefinirSenhaRequest req, RedefinicaoSenhaCasosDeUso uc, CancellationToken ct) =>
            {
                await uc.RedefinirAsync(token, req.Senha, ct);
                return TypedResults.NoContent();
            })
         .AllowAnonymous().RequireRateLimiting("login")
         .WithSummary("Grava a senha nova e encerra as sessões abertas da pessoa");

        g.MapPost("/refresh", async ([FromBody] RefreshRequest? req, AutenticacaoCasosDeUso uc, HttpContext http, CancellationToken ct) =>
            {
                var (token, viaCookie) = LerRefresh(http, req?.RefreshToken);
                return Responder(http, await uc.RenovarAsync(token, ct), viaCookie);
            })
         .AllowAnonymous().RequireRateLimiting("refresh")
         .WithSummary("Troca o refresh token por um novo par (rotação com detecção de reuso)");

        g.MapPost("/logout", async ([FromBody] RefreshRequest? req, AutenticacaoCasosDeUso uc, HttpContext http, CancellationToken ct) =>
            {
                await uc.SairAsync(LerRefresh(http, req?.RefreshToken).Token, ct);
                http.Response.Cookies.Delete(CookieRefresh, new CookieOptions { Path = CaminhoCookie });
                return TypedResults.NoContent();
            })
         .AllowAnonymous()
         .WithSummary("Encerra a sessão (revoga a família do refresh token)");

        g.MapPost("/trocar-empresa", async (TrocarEmpresaRequest req, AutenticacaoCasosDeUso uc, HttpContext http, CancellationToken ct) =>
            {
                var (token, viaCookie) = LerRefresh(http, req.RefreshToken);
                return Responder(http, await uc.TrocarEmpresaAsync(req.TenantId, token, ct), viaCookie);
            })
         .WithSummary("Emite tokens para outra empresa do mesmo usuário");

        g.MapGet("/me", async (AutenticacaoCasosDeUso uc, CancellationToken ct) => TypedResults.Ok(await uc.EuAsync(ct)))
         .WithSummary("Usuário, empresa ativa, tema, perfis e permissões efetivas");

        g.MapPut("/me/tema", async (TemaPreferidoRequest req, AutenticacaoCasosDeUso uc, CancellationToken ct) =>
            {
                await uc.DefinirTemaPreferidoAsync(req.Tema, ct);
                return TypedResults.NoContent();
            })
         .WithSummary("Salva o tema escolhido pelo próprio usuário");

        return api;
    }

    private static (string? Token, bool ViaCookie) LerRefresh(HttpContext http, string? doCorpo) =>
        !string.IsNullOrWhiteSpace(doCorpo) ? (doCorpo, false)
        : http.Request.Cookies.TryGetValue(CookieRefresh, out var c) ? (c, true)
        : (null, false);

    internal static SessaoResponse Responder(HttpContext http, SessaoEmitida s, bool usarCookie)
    {
        if (!usarCookie)
            return new SessaoResponse(s.AccessToken, s.AccessExpiraEm, s.RefreshToken, s.RefreshExpiraEm, s.TenantId, s.Empresas);

        http.Response.Cookies.Append(CookieRefresh, s.RefreshToken, new CookieOptions
        {
            HttpOnly = true,
            Secure = true,
            SameSite = SameSiteMode.Strict,
            Path = CaminhoCookie,
            Expires = s.RefreshExpiraEm,
        });
        return new SessaoResponse(s.AccessToken, s.AccessExpiraEm, null, s.RefreshExpiraEm, s.TenantId, s.Empresas);
    }
}
