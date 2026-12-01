using FskJornada.Domain.Comum;

namespace FskJornada.Domain.Core;

/// <summary>Convite para alguém criar a própria senha e entrar na empresa. O token vai só no
/// e-mail/link; no banco fica o hash. Vale 7 dias e é de uso único.</summary>
public class Convite : EntidadeDoTenant
{
    public static readonly TimeSpan Validade = TimeSpan.FromDays(7);

    private Convite() { }

    public Convite(string nome, string email, IEnumerable<Perfil> perfis, Guid? colaboradorId, string tokenHash, DateTimeOffset agora)
    {
        Nome = Garantir.Texto(nome, "Nome");
        Email = Usuario.NormalizarEmail(email);
        Perfis = perfis.Distinct().Order().ToList();
        if (Perfis.Count == 0) throw new DomainException("Informe ao menos um perfil.", "perfil_obrigatorio");
        ColaboradorId = colaboradorId;
        Renovar(tokenHash, agora);
    }

    public string Nome { get; private set; } = null!;
    public string Email { get; private set; } = null!;
    public List<Perfil> Perfis { get; private set; } = [];
    public Guid? ColaboradorId { get; private set; }
    public string TokenHash { get; private set; } = null!;
    public DateTimeOffset ExpiraEm { get; private set; }
    public DateTimeOffset? AceitoEm { get; private set; }
    public DateTimeOffset? CanceladoEm { get; private set; }
    public Guid? UsuarioId { get; private set; }

    public bool Pendente(DateTimeOffset agora) => AceitoEm is null && CanceladoEm is null && ExpiraEm > agora;

    public void Renovar(string tokenHash, DateTimeOffset agora)
    {
        if (AceitoEm is not null) throw new DomainException("Convite já aceito.", "convite_aceito");
        TokenHash = Garantir.Texto(tokenHash, "Token", 64);
        ExpiraEm = agora.Add(Validade);
        CanceladoEm = null;
    }

    public void Aceitar(Guid usuarioId, DateTimeOffset agora)
    {
        if (!Pendente(agora)) throw new DomainException("Este convite expirou ou já foi usado.", "convite_invalido");
        (UsuarioId, AceitoEm) = (usuarioId, agora);
    }

    public void Cancelar(DateTimeOffset agora)
    {
        if (AceitoEm is not null) throw new DomainException("Convite já aceito.", "convite_aceito");
        CanceladoEm ??= agora;
    }
}
