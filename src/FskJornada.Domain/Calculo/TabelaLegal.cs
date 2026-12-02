using FskJornada.Domain.Comum;

namespace FskJornada.Domain.Calculo;

public enum TipoTabelaLegal { Inss = 1, Irrf = 2, SimplesAnexoIII = 3, SimplesAnexoV = 4, ParametrosPj = 5, ParametrosTrabalho = 6 }

/// <summary>
/// Tabela legal com vigência (INSS, IRRF, anexos do Simples, parâmetros). Global: vale para todas as empresas.
/// O conteúdo fica em JSON para cada tipo evoluir sem migration; a aplicação só lê.
/// </summary>
public class TabelaLegal : Entidade
{
    private TabelaLegal() { }

    public TabelaLegal(TipoTabelaLegal tipo, DateOnly vigenciaInicio, string dados, string fonte)
    {
        Tipo = tipo;
        VigenciaInicio = vigenciaInicio;
        Dados = Garantir.Texto(dados, "Dados", 100_000);
        Fonte = Garantir.Texto(fonte, "Fonte", 300);
    }

    public TipoTabelaLegal Tipo { get; private set; }
    public DateOnly VigenciaInicio { get; private set; }
    /// <summary>Nula = vigente até nova tabela.</summary>
    public DateOnly? VigenciaFim { get; private set; }
    public string Dados { get; private set; } = null!;
    public string Fonte { get; private set; } = null!;

    /// <summary>Correção da mesma vigência (ex.: valor digitado errado na fonte). Fica na auditoria.</summary>
    public void Corrigir(string dados, string fonte)
    {
        Dados = Garantir.Texto(dados, "Dados", 100_000);
        Fonte = Garantir.Texto(fonte, "Fonte", 300);
    }
}
