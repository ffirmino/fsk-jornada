using FskJornada.Domain.Comum;

namespace FskJornada.Domain.Calculo;

public enum TipoSimulacao { Pj = 1, Clt = 2, Cooperado = 3, Comparativo = 4 }

/// <summary>
/// Simulação salva por uma pessoa (só ela vê). Guarda a entrada, não o resultado: ao abrir, recalcula com as tabelas
/// vigentes, para nunca mostrar número velho como se fosse atual.
/// </summary>
public class Simulacao : EntidadeDoTenant
{
    private Simulacao() { }

    public Simulacao(Guid usuarioId, TipoSimulacao tipo, string nome, string entrada)
    {
        UsuarioId = usuarioId;
        Tipo = tipo;
        Renomear(nome);
        Entrada = Garantir.Texto(entrada, "Entrada", 20_000);
    }

    public Guid UsuarioId { get; private set; }
    public TipoSimulacao Tipo { get; private set; }
    public string Nome { get; private set; } = null!;
    /// <summary>JSON da entrada da calculadora (camelCase).</summary>
    public string Entrada { get; private set; } = null!;

    public void Renomear(string nome) => Nome = Garantir.Texto(nome, "Nome", 120);
    public void AtualizarEntrada(string entrada) => Entrada = Garantir.Texto(entrada, "Entrada", 20_000);
}
