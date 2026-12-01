namespace FskJornada.Domain.Core;

/// <summary>Refresh token guardado só como hash. Tokens da mesma sessão formam uma família:
/// se um token já trocado for reapresentado (roubo), a família inteira é revogada.</summary>
public class RefreshToken
{
    private RefreshToken() { }

    public RefreshToken(Guid usuarioId, Guid tenantId, string tokenHash, Guid familiaId,
                        DateTimeOffset criadoEm, DateTimeOffset expiraEm, string? ip, string? userAgent)
    {
        (UsuarioId, TenantId, TokenHash, FamiliaId) = (usuarioId, tenantId, tokenHash, familiaId);
        (CriadoEm, ExpiraEm, Ip, UserAgent) = (criadoEm, expiraEm, ip, userAgent);
    }

    public Guid Id { get; private set; } = Guid.CreateVersion7();
    public Guid UsuarioId { get; private set; }
    public Guid TenantId { get; private set; }
    public string TokenHash { get; private set; } = null!;
    public Guid FamiliaId { get; private set; }
    public DateTimeOffset CriadoEm { get; private set; }
    public DateTimeOffset ExpiraEm { get; private set; }
    public DateTimeOffset? UsadoEm { get; private set; }
    public DateTimeOffset? RevogadoEm { get; private set; }
    public string? Ip { get; private set; }
    public string? UserAgent { get; private set; }

    public bool Ativo(DateTimeOffset agora) => UsadoEm is null && RevogadoEm is null && ExpiraEm > agora;
    public void MarcarUsado(DateTimeOffset agora) => UsadoEm = agora;
    public void Revogar(DateTimeOffset agora) => RevogadoEm ??= agora;
}
