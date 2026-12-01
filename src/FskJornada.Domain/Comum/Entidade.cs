namespace FskJornada.Domain.Comum;

/// <summary>Base das entidades: Id em UUID v7 (ordenável no tempo) e trilha de criação/alteração.</summary>
public abstract class Entidade
{
    public Guid Id { get; protected set; } = Guid.CreateVersion7();

    /// <summary>Preenchidos pelo interceptor de auditoria; o domínio não mexe.</summary>
    public DateTimeOffset CriadoEm { get; private set; }
    public Guid? CriadoPor { get; private set; }
    public DateTimeOffset? AtualizadoEm { get; private set; }
    public Guid? AtualizadoPor { get; private set; }
}

/// <summary>Entidade que pertence a uma empresa. O TenantId é preenchido pela infraestrutura
/// a partir do contexto da requisição e nunca vem do cliente.</summary>
public abstract class EntidadeDoTenant : Entidade
{
    public Guid TenantId { get; protected set; }
}

/// <summary>Propriedade que não deve aparecer no antes/depois da auditoria (ex.: hash de senha).</summary>
[AttributeUsage(AttributeTargets.Property)]
public sealed class NaoAuditarAttribute : Attribute;
