using FskJornada.Calculo.Tributario;

namespace FskJornada.Calculo.Tests.Tributario;

public class CalculadoraPjTests
{
    private static readonly TabelasVigentes T = Tabelas2026.Todas();

    [Theory]
    [InlineData(4500, 0)]          // até R$ 5 mil: zerado pelo redutor
    [InlineData(5000, 0)]
    [InlineData(6000, 394.54)]     // exemplo da Receita: 574,29 − 179,75
    [InlineData(7350, 945.54)]     // redutor arredonda para zero: (7350 − 607,20) × 27,5% − 908,73
    [InlineData(10000, 1674.29)]   // sem redutor: (10000 − 607,20) × 27,5% − 908,73
    public void Irrf_2026_com_desconto_simplificado(decimal rendimento, decimal esperado) =>
        Assert.Equal(esperado, CalculadoraPj.Irrf(rendimento, 0, 0, T.Irrf).Imposto);

    [Fact]
    public void Irrf_usa_deducoes_legais_quando_maiores_que_o_simplificado()
    {
        var r = CalculadoraPj.Irrf(10000, 932.31m, 1, T.Irrf);
        Assert.False(r.UsouSimplificado);
        Assert.Equal(1121.90m, r.Deducoes);
        Assert.Equal(Math.Round((10000 - 1121.90m) * 0.275m - 908.73m, 2), r.Imposto);
    }

    [Fact]
    public void Exemplo_completo_com_Fator_R_no_limite()
    {
        // R$ 20 mil/mês, pró-labore de R$ 5.600 = 28% → Anexo III, 2ª faixa.
        var r = CalculadoraPj.Calcular(new EntradaPj(20000, 5600), T);
        var c = r.Escolhido;
        Assert.Equal(("III", 2), (c.Anexo, c.Faixa));
        Assert.Equal(0.073m, c.AliquotaEfetiva);
        Assert.Equal(1460m, c.Das);
        Assert.Equal(616m, c.InssSocio);
        Assert.Equal(461.87m, c.IrrfTabela);   // (5600 − 616) × 27,5% − 908,73
        Assert.Equal(233.01m, c.RedutorIrrf);  // 978,62 − 0,133145 × 5600
        Assert.Equal(228.86m, c.Irrf);
        Assert.Equal(12940m, c.Lucro);
        Assert.Equal(0m, c.IrDividendos);
        Assert.Equal(17695.14m, c.LiquidoTotal);
        Assert.Equal(5600m, r.ProLaboreFatorR);
    }

    [Fact]
    public void Pro_labore_minimo_cai_no_Anexo_V()
    {
        var c = CalculadoraPj.Calcular(new EntradaPj(20000, 1621), T).Escolhido;
        Assert.Equal(("V", 2), (c.Anexo, c.Faixa));
        Assert.Equal(3225m, c.Das);            // 16,125%
        Assert.Equal(178.31m, c.InssSocio);
        Assert.Equal(0m, c.Irrf);
        Assert.Equal(16596.69m, c.LiquidoTotal);
    }

    [Fact]
    public void Ideal_fica_no_ponto_em_que_o_Fator_R_vira()
    {
        var r = CalculadoraPj.Calcular(new EntradaPj(20000), T);
        Assert.Equal("Ideal", r.Escolhido.Nome);
        Assert.Equal(5600m, r.Ideal.ProLabore);
        Assert.Equal(17695.14m, r.Ideal.LiquidoTotal);
        Assert.Contains(r.Comparacao, c => c.Nome == "Pró-labore mínimo" && c.Anexo == "V");
        Assert.True(r.Comparacao.All(c => c.LiquidoTotal <= r.Ideal.LiquidoTotal));
    }

    [Fact]
    public void Sem_Fator_R_no_Anexo_III_o_ideal_e_o_minimo()
    {
        var r = CalculadoraPj.Calcular(new EntradaPj(20000, Modo: ModoAnexo.AnexoIII), T);
        Assert.Equal(1621m, r.Ideal.ProLabore);
        Assert.Equal("III", r.Ideal.Anexo);
    }

    [Fact]
    public void Lucro_acima_de_50_mil_retem_10_por_cento_sobre_o_total()
    {
        var r = CalculadoraPj.Calcular(new EntradaPj(100000, 28000), T);
        var c = r.Escolhido;
        Assert.True(c.Lucro > 50000);
        Assert.Equal(Math.Round(c.Lucro * 0.10m, 2), c.IrDividendos);
        Assert.Contains(r.Avisos, a => a.Contains("10% retidos"));
        Assert.Contains(r.Avisos, a => a.Contains("IRPFM"));
    }

    [Fact]
    public void Inss_do_socio_para_no_teto()
    {
        var c = CalculadoraPj.Calcular(new EntradaPj(60000, 20000), T).Escolhido;
        Assert.Equal(932.31m, c.InssSocio); // 11% × 8.475,55
    }

    [Fact]
    public void Rbt12_e_folha_de_funcionarios_entram_no_Fator_R()
    {
        // Folha de funcionários já dá o Fator R: o ideal é o pró-labore mínimo, ainda no Anexo III.
        var r = CalculadoraPj.Calcular(new EntradaPj(30000, Rbt12: 300000, FolhaFuncionariosMensal: 8000), T);
        Assert.Equal(1621m, r.Ideal.ProLabore);
        Assert.Equal("III", r.Ideal.Anexo);
        Assert.Equal(Math.Round((1621m + 8000) * 12 / 300000, 4), r.Ideal.FatorR);
    }

    [Fact]
    public void Receita_acima_do_limite_avisa()
    {
        var r = CalculadoraPj.Calcular(new EntradaPj(500000, 140000), T);
        Assert.Contains(r.Avisos, a => a.Contains("sai do Simples"));
    }

    [Fact]
    public void Memoria_de_calculo_explica_cada_passo()
    {
        var c = CalculadoraPj.Calcular(new EntradaPj(20000, 5600), T).Escolhido;
        Assert.Contains(c.Memoria, m => m.Descricao == "DAS do mês" && m.Valor == 1460m);
        Assert.Contains(c.Memoria, m => m.Descricao.StartsWith("Redutor"));
        Assert.Contains(c.Memoria, m => m.Descricao == "No bolso" && m.Valor == 17695.14m);
    }
}
