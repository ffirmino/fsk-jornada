namespace FskJornada.Application.Abstracoes;

/// <summary>Quem está executando a operação. Na API vem do JWT; em jobs, do próprio job.</summary>
public interface IContextoExecucao
{
    Guid? TenantId { get; }
    Guid? UsuarioId { get; }
    string? Ip { get; }
    string? UserAgent { get; }
    string? CorrelationId { get; }
}

/// <summary>Permite ao login/refresh assumir a identidade antes de existir um JWT na requisição.
/// As próximas conexões com o banco passam a carregar esse usuário/empresa (RLS).</summary>
public interface IContextoSessao : IContextoExecucao
{
    void Assumir(Guid usuarioId, Guid? tenantId);
}

public interface IRelogio
{
    DateTimeOffset Agora { get; }
}

/// <summary>Lançada quando uma operação exige empresa ativa e não há uma no contexto.</summary>
public sealed class TenantNaoInformadoException()
    : InvalidOperationException("Nenhuma empresa ativa no contexto da requisição.");
