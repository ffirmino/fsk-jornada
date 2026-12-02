using static FskJornada.Calculo.Tributario.Formato;

namespace FskJornada.Calculo.Tributario;

/// <summary>
/// Comparativo CLT × PJ × Cooperado para o mesmo profissional. Faturamento PJ e produção do cooperado nulos =
/// o mesmo custo anual que a empresa teria com o CLT (a pergunta "quanto a empresa pagaria em cada modelo").
/// </summary>
public sealed record EntradaComparativo(
    EntradaClt Clt,
    decimal? FaturamentoPj = null,
    ModoAnexo ModoPj = ModoAnexo.FatorR,
    decimal DespesasPj = 0,
    int MesesPj = 12,
    decimal? ProducaoCooperado = null,
    decimal TaxaCooperativa = 0.10m,
    int MesesCooperado = 12);

public sealed record ColunaComparativo(
    string Modalidade, decimal ValorMensal, string RotuloValor, decimal CustoAnualContratante, decimal LiquidoAnual, decimal Fgts,
    decimal Beneficios, decimal TotalAnual, decimal MediaMensal, decimal Impostos, decimal OutrosCustos, decimal Carga, string Observacao);

public sealed record ResultadoComparativo(
    IReadOnlyList<ColunaComparativo> Colunas, decimal PjEquivalente, decimal CooperadoEquivalente,
    ResultadoClt Clt, ResultadoPj Pj, ResultadoCooperado Cooperado, IReadOnlyList<string> Avisos);

/// <summary>
/// Monta as três colunas na mesma base anual. CLT: líquido de 11 salários + férias + 13º, mais FGTS e benefícios.
/// PJ: líquido mensal (pró-labore ideal + lucro) × meses faturados. Cooperado: líquido × meses de produção.
/// Também acha o faturamento PJ e a produção de cooperado que igualam o pacote anual do CLT.
/// </summary>
public static class Comparativo
{
    public static ResultadoComparativo Calcular(EntradaComparativo e, TabelasVigentes t)
    {
        var clt = CalculadoraClt.Calcular(e.Clt, t);
        var mesesPj = Math.Clamp(e.MesesPj, 1, 12);
        var mesesCoop = Math.Clamp(e.MesesCooperado, 1, 12);
        var custoClt = clt.Anual.CustoEmpresa;

        var fat = e.FaturamentoPj is > 0 ? e.FaturamentoPj.Value : Arredondar(custoClt / mesesPj);
        var prod = e.ProducaoCooperado is > 0 ? e.ProducaoCooperado.Value : Arredondar(custoClt / mesesCoop);
        var pj = Pj(fat, e, t);
        var coop = Coop(prod, e, t);

        var colunas = new List<ColunaComparativo>
        {
            new("CLT", e.Clt.Salario, "salário", custoClt, clt.Anual.LiquidoTotal, clt.Anual.Fgts, clt.Anual.Beneficios, clt.Anual.PacoteTotal,
                Arredondar(clt.Anual.PacoteTotal / 12), clt.Anual.ImpostosEmpregado + (clt.Anual.EncargosEmpresa - clt.Anual.Fgts), 0,
                Math.Round((custoClt - clt.Anual.PacoteTotal) / custoClt, 4),
                "11 salários + férias com 1/3 + 13º; FGTS conta como patrimônio do empregado."),
            new("PJ", fat, "faturamento", fat * mesesPj, pj.Escolhido.LiquidoTotal * mesesPj, 0, 0, pj.Escolhido.LiquidoTotal * mesesPj,
                Arredondar(pj.Escolhido.LiquidoTotal * mesesPj / 12), pj.Escolhido.ImpostosTotais * mesesPj, pj.Escolhido.Despesas * mesesPj,
                Math.Round((fat * mesesPj - pj.Escolhido.LiquidoTotal * mesesPj) / (fat * mesesPj), 4),
                $"Simples, anexo {pj.Escolhido.Anexo}, pró-labore {(pj.Escolhido.Nome == "Ideal" ? "ideal" : "informado")} de {Moeda(pj.Escolhido.ProLabore)}; " +
                $"{mesesPj} meses faturados, sem férias remuneradas nem 13º."),
            new("Cooperado", prod, "produção", coop.CustoAnualContratante, coop.LiquidoAnual, 0, 0, coop.LiquidoAnual,
                Arredondar(coop.LiquidoAnual / 12), coop.ImpostosAnuais, (coop.TaxaAdministrativa + coop.Fundos) * mesesCoop,
                Math.Round((coop.CustoAnualContratante - coop.LiquidoAnual) / coop.CustoAnualContratante, 4),
                $"Taxa da cooperativa de {Pct(e.TaxaCooperativa)}; {mesesCoop} meses de produção, sem FGTS, férias ou 13º."),
        };

        var alvo = clt.Anual.PacoteTotal;
        var pjEq = Equivalente(v => Pj(v, e, t).Escolhido.LiquidoTotal * mesesPj, alvo);
        var coopEq = Equivalente(v => Coop(v, e, t).LiquidoAnual, alvo);

        var avisos = new List<string>();
        if (e.FaturamentoPj is not > 0 || e.ProducaoCooperado is not > 0)
            avisos.Add($"Sem valor informado, PJ e cooperado recebem o mesmo custo anual que o CLT custaria à empresa ({Moeda(custoClt)}).");
        avisos.Add("Benefícios, estabilidade, seguro-desemprego e aposentadoria pesam diferente em cada modelo e não entram nos números.");

        return new ResultadoComparativo(colunas, pjEq, coopEq, clt, pj, coop, avisos);
    }

    private static ResultadoPj Pj(decimal faturamento, EntradaComparativo e, TabelasVigentes t) =>
        CalculadoraPj.Calcular(new EntradaPj(faturamento, null, e.ModoPj, null, 0, e.DespesasPj, e.Clt.Dependentes), t);

    private static ResultadoCooperado Coop(decimal producao, EntradaComparativo e, TabelasVigentes t) =>
        CalculadoraCooperado.Calcular(new EntradaCooperado(producao, e.TaxaCooperativa, 0, e.Clt.Dependentes, 0, e.MesesCooperado), t);

    /// <summary>Menor valor mensal (em centavos) cujo resultado anual alcança o alvo. Bisseção; o resultado cresce com o valor.</summary>
    internal static decimal Equivalente(Func<decimal, decimal> anual, decimal alvo)
    {
        decimal lo = 1, hi = Math.Max(100, alvo);
        for (var i = 0; i < 20 && anual(hi) < alvo; i++) hi *= 2;
        while (hi - lo > 0.01m)
        {
            var meio = Math.Round((lo + hi) / 2, 2);
            if (meio == lo || meio == hi) break;
            if (anual(meio) >= alvo) hi = meio; else lo = meio;
        }
        return hi;
    }
}
