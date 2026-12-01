using FskJornada.Domain.Comum;

namespace FskJornada.Domain.Ponto;

/// <summary>Resultado da verificação diária da cadeia de hashes das marcações de uma empresa. Só INSERT.</summary>
public class VerificacaoCadeia : EntidadeDoTenant
{
    private VerificacaoCadeia() { }

    public VerificacaoCadeia(DateTimeOffset executadaEm, int colaboradores, long marcacoes, string falhas, int quantidadeFalhas)
    {
        ExecutadaEm = executadaEm;
        Colaboradores = colaboradores;
        Marcacoes = marcacoes;
        Falhas = falhas;
        QuantidadeFalhas = quantidadeFalhas;
    }

    public DateTimeOffset ExecutadaEm { get; private set; }
    public int Colaboradores { get; private set; }
    public long Marcacoes { get; private set; }
    /// <summary>JSON com colaborador, NSR e motivo de cada cadeia quebrada.</summary>
    public string Falhas { get; private set; } = null!;
    public int QuantidadeFalhas { get; private set; }
    public bool Integra => QuantidadeFalhas == 0;
}
