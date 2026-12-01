using System.Security.Claims;
using System.Security.Cryptography;
using System.Text;
using FskJornada.Application.Abstracoes;
using FskJornada.Domain.Core;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.AspNetCore.Authorization;
using Microsoft.IdentityModel.JsonWebTokens;
using Microsoft.IdentityModel.Tokens;

namespace FskJornada.Api.Infra;

public sealed class OpcoesJwt
{
    public string Emissor { get; set; } = "fsk-jornada";
    public string Publico { get; set; } = "fsk-jornada";
    public string Chave { get; set; } = string.Empty;
    public int MinutosAcesso { get; set; } = 15;
    public int DiasRefresh { get; set; } = 30;

    public SymmetricSecurityKey ChaveAssinatura()
    {
        var bytes = Encoding.UTF8.GetBytes(Chave);
        if (bytes.Length < 32)
            throw new InvalidOperationException("Jwt:Chave precisa de pelo menos 32 bytes. Configure via user-secrets ou variável de ambiente.");
        return new SymmetricSecurityKey(bytes);
    }
}

public sealed class EmissorTokens(OpcoesJwt opcoes, IRelogio relogio) : IEmissorTokens
{
    private static readonly JsonWebTokenHandler Handler = new();

    public TimeSpan ValidadeRefresh => TimeSpan.FromDays(opcoes.DiasRefresh);

    public TokenAcesso EmitirAcesso(Usuario usuario, Guid tenantId, IReadOnlyCollection<Perfil> perfis, Guid? colaboradorId)
    {
        var agora = relogio.Agora;
        var expira = agora.AddMinutes(opcoes.MinutosAcesso);
        var claims = new List<Claim>
        {
            new(ClaimsJornada.Usuario, usuario.Id.ToString()),
            new(ClaimsJornada.Tenant, tenantId.ToString()),
            new(ClaimsJornada.Nome, usuario.Nome),
            new(ClaimsJornada.Email, usuario.Email),
            new(JwtRegisteredClaimNames.Jti, Guid.CreateVersion7().ToString()),
        };
        if (colaboradorId is { } cid) claims.Add(new Claim(ClaimsJornada.Colaborador, cid.ToString()));
        if (usuario.EhSuperAdmin) claims.Add(new Claim(ClaimsJornada.SuperAdmin, "1"));
        claims.AddRange(perfis.Select(p => new Claim(ClaimsJornada.Perfil, p.ToString())));

        var token = Handler.CreateToken(new SecurityTokenDescriptor
        {
            Issuer = opcoes.Emissor,
            Audience = opcoes.Publico,
            Subject = new ClaimsIdentity(claims),
            IssuedAt = agora.UtcDateTime,
            NotBefore = agora.UtcDateTime,
            Expires = expira.UtcDateTime,
            SigningCredentials = new SigningCredentials(opcoes.ChaveAssinatura(), SecurityAlgorithms.HmacSha256),
        });
        return new TokenAcesso(token, expira);
    }

    public string NovoRefresh() => Base64UrlEncoder.Encode(RandomNumberGenerator.GetBytes(32));

    public string Hash(string refreshToken) =>
        Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(refreshToken)));
}

public static class AutenticacaoExtensions
{
    public static IServiceCollection AddAutenticacaoJornada(this IServiceCollection services, IConfiguration config)
    {
        var opcoes = config.GetSection("Jwt").Get<OpcoesJwt>() ?? new OpcoesJwt();
        var chave = opcoes.ChaveAssinatura(); // falha cedo se a chave estiver ausente/curta
        services.AddSingleton(opcoes);
        services.AddSingleton<IEmissorTokens, EmissorTokens>();

        services.AddAuthentication(JwtBearerDefaults.AuthenticationScheme)
            .AddJwtBearer(o =>
            {
                o.MapInboundClaims = false;
                o.TokenValidationParameters = new TokenValidationParameters
                {
                    ValidIssuer = opcoes.Emissor,
                    ValidAudience = opcoes.Publico,
                    IssuerSigningKey = chave,
                    NameClaimType = ClaimsJornada.Nome,
                    RoleClaimType = ClaimsJornada.Perfil,
                    ClockSkew = TimeSpan.FromSeconds(30),
                };
            });

        services.AddAuthorization(o =>
        {
            // Tudo exige login, salvo o que for marcado com AllowAnonymous.
            o.FallbackPolicy = new AuthorizationPolicyBuilder().RequireAuthenticatedUser().Build();
            foreach (var permissao in Permissoes.Todas)
                o.AddPolicy(permissao, p => p.RequireAuthenticatedUser().RequireAssertion(ctx =>
                    Permissoes.De(PerfisDo(ctx.User), ctx.User.HasClaim(ClaimsJornada.SuperAdmin, "1")).Contains(permissao)));
        });
        return services;
    }

    public static IEnumerable<Perfil> PerfisDo(ClaimsPrincipal user) =>
        user.FindAll(ClaimsJornada.Perfil).Select(c => Enum.TryParse<Perfil>(c.Value, out var p) ? p : (Perfil?)null)
            .OfType<Perfil>();
}
