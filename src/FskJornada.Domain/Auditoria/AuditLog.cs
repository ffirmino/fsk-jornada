namespace FskJornada.Domain.Auditoria;

/// <summary>Registro append-only de cada alteração (antes/depois em JSON). O app só tem INSERT/SELECT.</summary>
public class AuditLog
{
    private AuditLog() { }

    public AuditLog(Guid? tenantId, Guid? usuarioId, string acao, string entidade, string entidadeId,
                    string? antes, string? depois, string? ip, string? userAgent, string? correlationId,
                    DateTimeOffset criadoEm)
    {
        (TenantId, UsuarioId, Acao, Entidade, EntidadeId) = (tenantId, usuarioId, acao, entidade, entidadeId);
        (Antes, Depois, Ip, UserAgent, CorrelationId, CriadoEm) = (antes, depois, ip, userAgent, correlationId, criadoEm);
    }

    public long Id { get; private set; }
    public Guid? TenantId { get; private set; }
    public Guid? UsuarioId { get; private set; }
    public string Acao { get; private set; } = null!;
    public string Entidade { get; private set; } = null!;
    public string EntidadeId { get; private set; } = null!;
    public string? Antes { get; private set; }
    public string? Depois { get; private set; }
    public string? Ip { get; private set; }
    public string? UserAgent { get; private set; }
    public string? CorrelationId { get; private set; }
    public DateTimeOffset CriadoEm { get; private set; }
}
