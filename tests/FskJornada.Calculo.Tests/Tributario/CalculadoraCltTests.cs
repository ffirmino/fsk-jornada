using FskJornada.Calculo.Tributario;

namespace FskJornada.Calculo.Tests.Tributario;

/// <summary>Valores conferidos à mão com as tabelas de 2026 (contas nos comentários).</summary>
public class CalculadoraCltTests
{
    private static readonly TabelasVigentes T = Tabelas2026.Todas();

    [Theory]
    [InlineData(1621, 121.58)]     // 7,5% × 1.621
    [InlineData(3000, 248.60)]     // 121,575 + 115,3656 + 11,6592 (= 3.000 × 12% − 111,40)
    [InlineData(5000, 501.51)]     // + 174,1716 + 90,4022
    [InlineData(8475.55, 988.09)]  // teto
    [InlineData(20000, 988.09)]
    public void Inss_do_empregado_progressivo(decimal salario, decimal esperado) =>
        Assert.Equal(esperado, Previdencia.InssEmpregado(salario, T.Inss));

    [Theory]
    [InlineData(3000, 2751.40)]    // 13º de R$ 3 mil: só INSS (IR zerado pelo redutor)
    [InlineData(10000, 7442.36)]   // 10.000 − 988,09 − ((10.000 − 988,09) × 27,5% − 908,73)
    public void Decimo_terceiro_com_tributacao_exclusiva(decimal salario, decimal liquido) =>
        Assert.Equal(liquido, CalculadoraClt.Calcular(new EntradaClt(salario), T).Anual.DecimoLiquido);

    [Fact]
    public void Salario_de_5_mil_no_Simples()
    {
        var r = CalculadoraClt.Calcular(new EntradaClt(5000), T);

        Assert.Equal(501.51m, r.Mensal.Inss);
        Assert.Equal(0, r.Mensal.Irrf);                 // até R$ 5 mil: zerado
        Assert.Equal(4498.49m, r.Mensal.Liquido);
        Assert.Equal(400, r.Mensal.Fgts);
        Assert.Equal(0, r.Mensal.EncargosPatronais);    // patronal no DAS
        Assert.Equal(6000.00m, r.Mensal.CustoEmpresa);  // 5.000 + 400 + 416,67 (13º) + 138,89 (1/3 de férias) + 8% × 555,56

        // Férias: 6.666,67 − INSS 734,85 − IRRF (722,52 − redutor 90,99) = 5.300,29
        Assert.Equal(6666.67m, r.Anual.FeriasBruto);
        Assert.Equal(734.85m, r.Anual.FeriasInss);
        Assert.Equal(631.53m, r.Anual.FeriasIrrf);
        Assert.Equal(5300.29m, r.Anual.FeriasLiquido);
        Assert.Equal(59282.17m, r.Anual.LiquidoTotal);  // 11 × 4.498,49 + 5.300,29 + 4.498,49
        Assert.Equal(5333.33m, r.Anual.Fgts);           // 8% × 5.000 × 13⅓
        Assert.Equal(64615.50m, r.Anual.PacoteTotal);
        Assert.Equal(72000.00m, r.Anual.CustoEmpresa);  // 60.000 + 5.000 + 1.666,67 + 5.333,33
    }

    [Fact]
    public void Lucro_presumido_soma_patronal_rat_e_terceiros()
    {
        var r = CalculadoraClt.Calcular(new EntradaClt(5000, Regime: RegimeEmpregador.LucroPresumidoOuReal), T);
        Assert.Equal(0.278m, r.Mensal.AliquotaPatronal);   // 20% + 2% × 1,0 + 5,8%
        Assert.Equal(1390, r.Mensal.EncargosPatronais);
        Assert.Equal(72000 + 18533.33m, r.Anual.CustoEmpresa); // + 27,8% × 66.666,67
        // O custo do mês, × 12, fecha com o custo do ano (o mês de férias não é contado duas vezes).
        Assert.InRange(r.Mensal.CustoEmpresa * 12 - r.Anual.CustoEmpresa, -1m, 1m);

        var anexoIV = CalculadoraClt.Calcular(new EntradaClt(5000, Regime: RegimeEmpregador.SimplesAnexoIV, Rat: 0.03m, Fap: 1.5m), T);
        Assert.Equal(0.245m, anexoIV.Mensal.AliquotaPatronal); // 20% + 3% × 1,5, sem terceiros
    }

    [Fact]
    public void Horas_extras_noturno_e_dsr_entram_no_bruto()
    {
        // Hora = 2.200 ÷ 220 = 10. HE: 10 × 1,5 × 10 + 10 × 2 × 2 = 190. Noturno: 10 × 20% × 20 = 40. DSR: 230 ÷ 25 × 5 = 46.
        var r = CalculadoraClt.Calcular(new EntradaClt(2200, HorasExtras50: 10, HorasExtras100: 2, HorasNoturnas: 20), T);
        Assert.Equal(190, r.Mensal.HorasExtras);
        Assert.Equal(40, r.Mensal.AdicionalNoturno);
        Assert.Equal(46, r.Mensal.Dsr);
        Assert.Equal(2476, r.Mensal.Bruto);
        Assert.Equal(r.Mensal.Bruto, r.Anual.DecimoBruto);
    }

    [Fact]
    public void Vale_transporte_desconta_ate_6_por_cento_e_dependentes_reduzem_o_irrf()
    {
        var r = CalculadoraClt.Calcular(new EntradaClt(3000, ValeTransporteCusto: 400), T);
        Assert.Equal(180, r.Mensal.DescontoValeTransporte);      // 6% × 3.000
        Assert.Equal(220, r.Mensal.ValeTransporteEmpresa);

        var sem = CalculadoraClt.Calcular(new EntradaClt(9000), T).Mensal.Irrf;
        var com = CalculadoraClt.Calcular(new EntradaClt(9000, Dependentes: 2), T).Mensal.Irrf;
        Assert.InRange(sem - com, 104.26m, 104.28m);  // 2 × 189,59 × 27,5% = 104,27 (± arredondamento)
    }
}

public class CalculadoraCooperadoTests
{
    private static readonly TabelasVigentes T = Tabelas2026.Todas();

    [Fact]
    public void Producao_de_10_mil_com_taxa_de_10_por_cento()
    {
        var r = CalculadoraCooperado.Calcular(new EntradaCooperado(10000), T);
        Assert.Equal(1000, r.TaxaAdministrativa);
        Assert.Equal(9000, r.Remuneracao);
        Assert.Equal(1695.11m, r.Inss);      // 20% × teto 8.475,55
        Assert.Equal(1100.11m, r.Irrf);      // (9.000 − 1.695,11) × 27,5% − 908,73
        Assert.Equal(6204.78m, r.Liquido);
        Assert.Equal(6204.78m * 12, r.LiquidoAnual);
    }

    [Fact]
    public void Ate_5_mil_de_remuneracao_nao_tem_irrf()
    {
        var r = CalculadoraCooperado.Calcular(new EntradaCooperado(5000, TaxaAdministrativa: 0), T);
        Assert.Equal(1000, r.Inss);
        Assert.Equal(0, r.Irrf);
        Assert.Equal(4000, r.Liquido);
    }
}

public class ComparativoTests
{
    private static readonly TabelasVigentes T = Tabelas2026.Todas();

    [Fact]
    public void Sem_valores_PJ_e_cooperado_recebem_o_custo_do_CLT()
    {
        var r = Comparativo.Calcular(new EntradaComparativo(new EntradaClt(5000)), T);
        Assert.Equal(["CLT", "PJ", "Cooperado"], r.Colunas.Select(c => c.Modalidade));
        Assert.All(r.Colunas, c => Assert.Equal(72000m, c.CustoAnualContratante));
        Assert.Equal(6000, r.Colunas[1].ValorMensal);
        Assert.Equal(64615.50m, r.Colunas[0].TotalAnual);
    }

    [Fact]
    public void Equivalentes_igualam_o_pacote_anual_do_CLT()
    {
        var r = Comparativo.Calcular(new EntradaComparativo(new EntradaClt(8000), FaturamentoPj: 10000, ProducaoCooperado: 10000), T);
        var alvo = r.Colunas[0].TotalAnual;

        var pj = CalculadoraPj.Calcular(new EntradaPj(r.PjEquivalente), T).Escolhido.LiquidoTotal * 12;
        var pjMenos = CalculadoraPj.Calcular(new EntradaPj(r.PjEquivalente - 0.02m), T).Escolhido.LiquidoTotal * 12;
        Assert.True(pj >= alvo && pjMenos < alvo, $"PJ {r.PjEquivalente}: {pj} / {pjMenos} vs {alvo}");

        var coop = CalculadoraCooperado.Calcular(new EntradaCooperado(r.CooperadoEquivalente), T).LiquidoAnual;
        Assert.True(coop >= alvo && coop - alvo < 1, $"Cooperado {r.CooperadoEquivalente}: {coop} vs {alvo}");
    }

    [Fact]
    public void Meses_faturados_reduzem_o_anual_do_PJ()
    {
        var doze = Comparativo.Calcular(new EntradaComparativo(new EntradaClt(6000), FaturamentoPj: 12000), T).Colunas[1];
        var onze = Comparativo.Calcular(new EntradaComparativo(new EntradaClt(6000), FaturamentoPj: 12000, MesesPj: 11), T).Colunas[1];
        Assert.Equal(doze.LiquidoAnual / 12 * 11, onze.LiquidoAnual);
    }
}
