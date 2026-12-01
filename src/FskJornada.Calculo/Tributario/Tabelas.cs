namespace FskJornada.Calculo.Tributario;

/// <summary>Faixa de tabela progressiva. <see cref="Ate"/> nulo = última faixa (sem limite).</summary>
public sealed record FaixaProgressiva(decimal? Ate, decimal Aliquota, decimal Deduzir);

/// <summary>INSS do ano: tabela do empregado (usada no CLT, Fase 2), teto, salário mínimo e a alíquota
/// do contribuinte individual (sócio com pró-labore).</summary>
public sealed record TabelaInss(IReadOnlyList<FaixaProgressiva> FaixasEmpregado, decimal Teto, decimal SalarioMinimo, decimal AliquotaContribuinteIndividual);

/// <summary>IRRF mensal: tabela progressiva, deduções e o redutor da Lei 15.270/2025.</summary>
public sealed record TabelaIrrf(
    IReadOnlyList<FaixaProgressiva> Faixas, decimal DeducaoDependente, decimal DescontoSimplificado,
    decimal RedutorLimiteIsencao, decimal RedutorMaximo, decimal RedutorLimiteSuperior, decimal RedutorConstante, decimal RedutorFator);

/// <summary>Um anexo do Simples Nacional: faixas por RBT12 com alíquota nominal e parcela a deduzir.</summary>
public sealed record TabelaSimples(string Anexo, IReadOnlyList<FaixaProgressiva> Faixas);

/// <summary>Parâmetros soltos: Fator R, retenção de dividendos (Lei 15.270), limite do imposto mínimo anual.</summary>
public sealed record ParametrosPj(decimal FatorRMinimo, decimal DividendosLimiteMensal, decimal DividendosAliquota, decimal IrpfmLimiteAnual, decimal LimiteSimples);

/// <summary>Tabelas vigentes numa data, com a fonte para mostrar na tela.</summary>
public sealed record TabelasVigentes(TabelaInss Inss, TabelaIrrf Irrf, TabelaSimples AnexoIII, TabelaSimples AnexoV, ParametrosPj Parametros,
                                     IReadOnlyList<string> Fontes);
