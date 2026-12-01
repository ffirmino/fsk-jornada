namespace FskJornada.Calculo.Tributario;

/// <summary>
/// Valores de 2026, usados para semear o banco (calculo.tabela_legal) e nos testes.
/// Novos anos entram como novas linhas no banco, com vigência; esta classe não muda.
/// </summary>
public static class Tabelas2026
{
    public static readonly DateOnly Vigencia = new(2026, 1, 1);

    /// <summary>Portaria Interministerial MPS/MF nº 13/2026 e Decreto nº 12.797/2025 (salário mínimo).</summary>
    public static readonly TabelaInss Inss = new(
        [new(1621.00m, 0.075m, 0m), new(2902.84m, 0.09m, 24.32m), new(4354.27m, 0.12m, 111.40m), new(8475.55m, 0.14m, 198.49m)],
        Teto: 8475.55m, SalarioMinimo: 1621.00m, AliquotaContribuinteIndividual: 0.11m);

    /// <summary>Tabela progressiva mensal (Lei 15.191/2025) e redução da Lei 15.270/2025.</summary>
    public static readonly TabelaIrrf Irrf = new(
        [new(2428.80m, 0m, 0m), new(2826.65m, 0.075m, 182.16m), new(3751.05m, 0.15m, 394.16m), new(4664.68m, 0.225m, 675.49m), new(null, 0.275m, 908.73m)],
        DeducaoDependente: 189.59m, DescontoSimplificado: 607.20m,
        RedutorLimiteIsencao: 5000m, RedutorMaximo: 312.89m, RedutorLimiteSuperior: 7350m, RedutorConstante: 978.62m, RedutorFator: 0.133145m);

    /// <summary>LC 123/2006, Anexo III (redação da LC 155/2016).</summary>
    public static readonly TabelaSimples AnexoIII = new("III",
        [new(180000m, 0.06m, 0m), new(360000m, 0.112m, 9360m), new(720000m, 0.135m, 17640m),
         new(1800000m, 0.16m, 35640m), new(3600000m, 0.21m, 125640m), new(4800000m, 0.33m, 648000m)]);

    /// <summary>LC 123/2006, Anexo V (redação da LC 155/2016).</summary>
    public static readonly TabelaSimples AnexoV = new("V",
        [new(180000m, 0.155m, 0m), new(360000m, 0.18m, 4500m), new(720000m, 0.195m, 9900m),
         new(1800000m, 0.205m, 17100m), new(3600000m, 0.23m, 62100m), new(4800000m, 0.305m, 540000m)]);

    /// <summary>Fator R (LC 123, art. 18, §5º-J e §5º-M) e retenção de dividendos / IRPFM (Lei 15.270/2025).</summary>
    public static readonly ParametrosPj Parametros = new(FatorRMinimo: 0.28m, DividendosLimiteMensal: 50000m, DividendosAliquota: 0.10m,
        IrpfmLimiteAnual: 600000m, LimiteSimples: 4800000m);

    public static TabelasVigentes Todas() => new(Inss, Irrf, AnexoIII, AnexoV, Parametros,
        ["INSS: Portaria Interministerial MPS/MF nº 13/2026", "IRRF: Lei 15.191/2025 e redução da Lei 15.270/2025",
         "Simples Nacional: LC 123/2006, anexos III e V", "Dividendos e IRPFM: Lei 15.270/2025"]);
}
