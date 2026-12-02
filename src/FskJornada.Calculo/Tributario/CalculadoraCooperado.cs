using static FskJornada.Calculo.Tributario.Formato;

namespace FskJornada.Calculo.Tributario;

/// <summary>
/// Cooperado de cooperativa de trabalho. <paramref name="Producao"/> é o valor faturado pela cooperativa ao contratante
/// pelo trabalho do cooperado no mês. Taxa administrativa e fundos variam por cooperativa: são informados.
/// </summary>
public sealed record EntradaCooperado(
    decimal Producao,
    decimal TaxaAdministrativa = 0.10m,
    decimal Fundos = 0,
    int Dependentes = 0,
    decimal OutrosDescontos = 0,
    int MesesNoAno = 12);

public sealed record ResultadoCooperado(
    decimal Producao, decimal TaxaAdministrativa, decimal Fundos, decimal Remuneracao, decimal Inss, decimal Irrf, decimal RedutorIrrf,
    decimal OutrosDescontos, decimal Liquido, decimal LiquidoAnual, decimal CustoAnualContratante, decimal ImpostosAnuais,
    decimal CargaTotal, IReadOnlyList<LinhaMemoria> Memoria, IReadOnlyList<string> Avisos);

/// <summary>
/// Calculadora do cooperado. Função pura.
/// Produção − taxa da cooperativa − fundos = remuneração; INSS de 20% (contribuinte individual, retido pela cooperativa) até o teto;
/// IRRF pela tabela mensal com o redutor de 2026. Sem FGTS, férias ou 13º.
/// </summary>
public static class CalculadoraCooperado
{
    public static ResultadoCooperado Calcular(EntradaCooperado e, TabelasVigentes t)
    {
        if (e.Producao <= 0) throw new ArgumentException("Informe a produção mensal.", nameof(e));
        var mem = new List<LinhaMemoria>();
        var avisos = new List<string>();
        var aliquota = t.Trabalho.AliquotaCooperado;

        var taxa = Arredondar(e.Producao * e.TaxaAdministrativa);
        var fundos = Arredondar(e.Producao * e.Fundos);
        var remuneracao = e.Producao - taxa - fundos;
        mem.Add(new("Mês", "Produção faturada", "", e.Producao));
        mem.Add(new("Mês", "Taxa administrativa da cooperativa", $"{Pct(e.TaxaAdministrativa)} × {Moeda(e.Producao)}", taxa));
        if (fundos > 0) mem.Add(new("Mês", "Fundos e reservas", $"{Pct(e.Fundos)} × {Moeda(e.Producao)}", fundos));
        mem.Add(new("Mês", "Remuneração do cooperado", "produção − taxa − fundos", remuneracao));

        var baseInss = Math.Min(remuneracao, t.Inss.Teto);
        var inss = Arredondar(baseInss * aliquota);
        mem.Add(new("Descontos", "INSS (contribuinte individual)", $"{Pct(aliquota)} × {Moeda(baseInss)}" + (remuneracao > t.Inss.Teto ? " (teto)" : ""), inss));
        var ir = CalculadoraPj.Irrf(remuneracao, inss, e.Dependentes, t.Irrf);
        mem.Add(new("Descontos", "Base do IRRF", ir.UsouSimplificado
            ? $"{Moeda(remuneracao)} − desconto simplificado {Moeda(ir.Deducoes)}"
            : $"{Moeda(remuneracao)} − INSS − {e.Dependentes} dependente(s)", ir.Base));
        if (ir.Redutor > 0) mem.Add(new("Descontos", "Redutor da Lei 15.270/2025", ir.ContaRedutor, ir.Redutor));
        mem.Add(new("Descontos", "IRRF", ir.Tabela > 0 ? $"{ir.Faixa}, menos o redutor" : "faixa isenta", ir.Imposto));
        if (e.OutrosDescontos > 0) mem.Add(new("Descontos", "Outros descontos", "informado", e.OutrosDescontos));
        var liquido = remuneracao - inss - ir.Imposto - e.OutrosDescontos;
        mem.Add(new("Descontos", "Líquido do mês", "remuneração − descontos", liquido));

        var meses = Math.Clamp(e.MesesNoAno, 1, 12);
        var liquidoAno = liquido * meses;
        var impostosAno = (inss + ir.Imposto) * meses;
        var custoAno = e.Producao * meses;
        mem.Add(new("Ano", "Líquido no ano", $"{meses} × {Moeda(liquido)}", liquidoAno));
        mem.Add(new("Ano", "Custo anual do contratante", $"{meses} × {Moeda(e.Producao)}", custoAno));

        avisos.Add("Cooperado não tem FGTS, férias remuneradas nem 13º, salvo o que o estatuto da cooperativa prever (sobras, fundos).");
        if (meses < 12) avisos.Add($"Considerando {meses} meses de produção no ano (os demais sem renda).");
        if (e.TaxaAdministrativa is < 0.03m or > 0.25m)
            avisos.Add("Taxa administrativa fora do comum (3% a 25%): confira com a cooperativa.");
        if (remuneracao < t.Inss.SalarioMinimo)
            avisos.Add($"Remuneração abaixo do salário mínimo ({Moeda(t.Inss.SalarioMinimo)}): o INSS mínimo é sobre o mínimo, se for a única atividade.");

        return new ResultadoCooperado(e.Producao, taxa, fundos, remuneracao, inss, ir.Imposto, ir.Redutor, e.OutrosDescontos, liquido,
            liquidoAno, custoAno, impostosAno, Math.Round((taxa + fundos + inss + ir.Imposto) / e.Producao, 4), mem, avisos);
    }
}
