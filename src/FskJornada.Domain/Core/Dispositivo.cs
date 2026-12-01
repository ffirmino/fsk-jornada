using FskJornada.Domain.Comum;

namespace FskJornada.Domain.Core;

public enum TipoDispositivo { Extensao = 1, Android = 2, Portal = 3 }

/// <summary>Aparelho/navegador autorizado a registrar ponto para um colaborador. O token fica só
/// no dispositivo; no banco vai o hash. Revogar bloqueia novas marcações na hora.</summary>
public class Dispositivo : EntidadeDoTenant
{
    private Dispositivo() { }

    public Dispositivo(Guid colaboradorId, TipoDispositivo tipo, string nome, string tokenHash, DateTimeOffset agora)
    {
        ColaboradorId = colaboradorId;
        Tipo = tipo;
        Nome = Garantir.Texto(nome, "Nome do dispositivo", 120);
        TokenHash = Garantir.Texto(tokenHash, "Token", 64);
        UltimoUsoEm = agora;
    }

    public Guid ColaboradorId { get; private set; }
    public TipoDispositivo Tipo { get; private set; }
    public string Nome { get; private set; } = null!;
    public string TokenHash { get; private set; } = null!;
    public DateTimeOffset? UltimoUsoEm { get; private set; }
    public DateTimeOffset? RevogadoEm { get; private set; }

    public bool Ativo => RevogadoEm is null;
    public void RegistrarUso(DateTimeOffset agora) => UltimoUsoEm = agora;
    public void Revogar(DateTimeOffset agora) => RevogadoEm ??= agora;
}
