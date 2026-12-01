using FskJornada.Application.Abstracoes;

namespace FskJornada.Api.Infra;

/// <summary>Empresa e usuário vêm do JWT (claims "tid" e "sub"). Login e refresh, que ainda não
/// têm token, assumem a identidade via <see cref="Assumir"/> depois de validar as credenciais.</summary>
public sealed class ContextoExecucaoHttp(IHttpContextAccessor acessor) : IContextoSessao
{
    private (Guid Usuario, Guid? Tenant)? _assumido;
    private HttpContext? Http => acessor.HttpContext;

    public Guid? TenantId => _assumido is { } a ? a.Tenant : Claim(ClaimsJornada.Tenant);
    public Guid? UsuarioId => _assumido?.Usuario ?? Claim(ClaimsJornada.Usuario);
    public string? Ip => Http?.Connection.RemoteIpAddress?.ToString();
    public string? UserAgent => Http?.Request.Headers.UserAgent.ToString() is { Length: > 0 } ua ? ua[..Math.Min(ua.Length, 500)] : null;
    public string? CorrelationId => Http?.TraceIdentifier;

    public void Assumir(Guid usuarioId, Guid? tenantId) => _assumido = (usuarioId, tenantId);

    private Guid? Claim(string tipo) =>
        Guid.TryParse(Http?.User.FindFirst(tipo)?.Value, out var g) ? g : null;
}

public static class ClaimsJornada
{
    public const string Usuario = "sub";
    public const string Tenant = "tid";
    public const string Colaborador = "cid";
    public const string Perfil = "role";
    public const string Nome = "name";
    public const string Email = "email";
    /// <summary>Administrador do sistema (tabelas legais e rotinas).</summary>
    public const string SuperAdmin = "sa";
}
