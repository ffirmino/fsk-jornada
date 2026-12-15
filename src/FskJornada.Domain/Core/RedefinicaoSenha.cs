namespace FskJornada.Domain.Core;

/// <summary>
/// Pedido de nova senha ("Esqueci minha senha" ou link gerado pelo administrador). Guarda só o hash do
/// token: o link vai por e-mail e não pode ser reconstruído a partir do banco. Vale uma vez e por pouco tempo.
/// Não pertence a uma empresa: o usuário é o mesmo em todas as empresas em que tem acesso.
/// </summary>
public class RedefinicaoSenha
{
    /// <summary>Link pedido pela própria pessoa na tela de login.</summary>
    public static readonly TimeSpan ValidadePedido = TimeSpan.FromHours(1);
    /// <summary>Link gerado pelo administrador para repassar por outro canal (WhatsApp, Teams).</summary>
    public static readonly TimeSpan ValidadeAdministrador = TimeSpan.FromHours(24);

    private RedefinicaoSenha() { }

    public RedefinicaoSenha(Guid usuarioId, string tokenHash, DateTimeOffset agora, TimeSpan validade, Guid? geradoPor)
    {
        UsuarioId = usuarioId;
        TokenHash = tokenHash;
        CriadoEm = agora;
        ExpiraEm = agora.Add(validade);
        GeradoPor = geradoPor;
    }

    public Guid Id { get; private set; } = Guid.CreateVersion7();
    public Guid UsuarioId { get; private set; }
    public string TokenHash { get; private set; } = null!;
    public DateTimeOffset CriadoEm { get; private set; }
    public DateTimeOffset ExpiraEm { get; private set; }
    public DateTimeOffset? UsadoEm { get; private set; }
    public DateTimeOffset? CanceladoEm { get; private set; }
    /// <summary>Administrador que gerou o link; nulo quando a própria pessoa pediu.</summary>
    public Guid? GeradoPor { get; private set; }

    public bool Valido(DateTimeOffset agora) => UsadoEm is null && CanceladoEm is null && ExpiraEm > agora;
    public void Usar(DateTimeOffset agora) => UsadoEm ??= agora;
    public void Cancelar(DateTimeOffset agora) => CanceladoEm ??= agora;
}
