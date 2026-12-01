namespace FskJornada.Calculo.Tributario;

public enum ModoAnexo { FatorR = 1, AnexoIII = 2, AnexoV = 3 }

/// <summary>
/// Entrada da simulação mensal. Sem RBT12/folha informados, supõe o mesmo mês repetido 12 vezes.
/// <paramref name="ProLabore"/> nulo = usar o pró-labore ideal.
/// </summary>
public sealed record EntradaPj(
    decimal FaturamentoMensal,
    decimal? ProLabore = null,
    ModoAnexo Modo = ModoAnexo.FatorR,
    decimal? Rbt12 = null,
    decimal FolhaFuncionariosMensal = 0,
    decimal OutrasDespesasMensais = 0,
    int Dependentes = 0);

public sealed record LinhaMemoria(string Grupo, string Descricao, string Conta, decimal Valor);

public sealed record CenarioPj(
    string Nome, decimal ProLabore, string Anexo, decimal FatorR, int Faixa, decimal AliquotaNominal, decimal ParcelaDeduzir,
    decimal AliquotaEfetiva, decimal Das, decimal InssSocio, decimal DeducoesIrrf, bool UsouSimplificado, decimal BaseIrrf,
    decimal IrrfTabela, decimal RedutorIrrf, decimal Irrf, decimal ProLaboreLiquido, decimal Despesas, decimal Lucro,
    decimal IrDividendos, decimal LucroLiquido, decimal LiquidoTotal, decimal ImpostosTotais, decimal CargaTotal,
    IReadOnlyList<LinhaMemoria> Memoria);

public sealed record ResultadoPj(
    CenarioPj Escolhido, CenarioPj Ideal, IReadOnlyList<CenarioPj> Comparacao, decimal ProLaboreFatorR, IReadOnlyList<string> Avisos);

/// <summary>
/// Calculadora PJ no Simples Nacional (Anexo III ou V, com Fator R). Função pura.
/// Pró-labore: INSS de 11% (contribuinte individual) até o teto e IRRF pela tabela mensal com o redutor de 2026.
/// A CPP (INSS patronal) dos anexos III e V já está dentro do DAS.
/// Lucro = faturamento − DAS − pró-labore − folha − despesas; distribuído por inteiro, com retenção de 10%
/// sobre o total quando passa do limite mensal (Lei 15.270/2025).
/// </summary>
public static class CalculadoraPj
{
    public static ResultadoPj Calcular(EntradaPj e, TabelasVigentes t)
    {
        if (e.FaturamentoMensal <= 0) throw new ArgumentException("Informe o faturamento mensal.", nameof(e));
        var avisos = new List<string>();
        var minimo = t.Inss.SalarioMinimo;
        var rbt12 = e.Rbt12 is > 0 ? e.Rbt12.Value : e.FaturamentoMensal * 12;

        if (rbt12 > t.Parametros.LimiteSimples)
            avisos.Add($"Receita de 12 meses acima de {Moeda(t.Parametros.LimiteSimples)}: a empresa sai do Simples Nacional. O cálculo usa a última faixa só como referência.");

        // Pró-labore mínimo que leva o Fator R a 28% (supondo a folha dos funcionários constante).
        var fatorR = Arredondar(Math.Max(minimo, t.Parametros.FatorRMinimo * rbt12 / 12 - e.FolhaFuncionariosMensal), cima: true);

        CenarioPj Simular(string nome, decimal pl) => Cenario(nome, pl, e, rbt12, t);

        // Pró-labore ideal: o que deixa mais dinheiro no bolso. Varre de R$ 5 em R$ 5 e testa os pontos de virada.
        var teto = Math.Max(minimo, e.FaturamentoMensal - e.FolhaFuncionariosMensal - e.OutrasDespesasMensais);
        var candidatos = new SortedSet<decimal> { minimo, Math.Min(fatorR, teto), t.Inss.Teto };
        var passo = Math.Max(5m, Math.Round(teto / 4000m));
        for (var v = minimo; v <= teto; v += passo) candidatos.Add(Arredondar(v));
        candidatos.RemoveWhere(v => v < minimo || v > teto);
        var ideal = candidatos.Select(v => Simular("Ideal", v)).OrderByDescending(c => c.LiquidoTotal).ThenBy(c => c.ProLabore).First();

        var escolhido = e.ProLabore is { } pl ? Simular("Informado", Math.Max(pl, 0)) : ideal with { Nome = "Ideal" };
        if (e.ProLabore is { } p && p < minimo)
            avisos.Add($"Pró-labore abaixo do salário mínimo ({Moeda(minimo)}): a contribuição do sócio não pode ser menor que 11% do mínimo.");

        var comparacao = new List<CenarioPj> { Simular("Pró-labore mínimo", minimo) };
        if (e.Modo == ModoAnexo.FatorR && fatorR <= teto) comparacao.Add(Simular("Fator R (28%)", fatorR));
        comparacao.Add(ideal);
        if (e.ProLabore is not null) comparacao.Add(escolhido);
        comparacao = comparacao.GroupBy(c => c.ProLabore).Select(g => g.Last()).OrderBy(c => c.ProLabore).ToList();

        var anual = (escolhido.ProLabore + escolhido.Lucro) * 12;
        if (anual > t.Parametros.IrpfmLimiteAnual)
            avisos.Add($"Renda anual estimada de {Moeda(anual)}: acima de {Moeda(t.Parametros.IrpfmLimiteAnual)} entra o imposto mínimo anual (IRPFM) na declaração, que esta simulação não calcula.");
        if (escolhido.Lucro < 0)
            avisos.Add("O pró-labore e as despesas passam do que sobra depois do DAS: a empresa fica no prejuízo.");
        if (escolhido.IrDividendos > 0)
            avisos.Add($"Lucro acima de {Moeda(t.Parametros.DividendosLimiteMensal)} no mês: 10% retidos sobre o total. Distribuir em meses diferentes evita a retenção.");

        return new ResultadoPj(escolhido, ideal, comparacao, fatorR, avisos);
    }

    private static CenarioPj Cenario(string nome, decimal proLabore, EntradaPj e, decimal rbt12, TabelasVigentes t)
    {
        var mem = new List<LinhaMemoria>();
        var fat = e.FaturamentoMensal;

        // 1. Simples Nacional
        var folha12 = (proLabore + e.FolhaFuncionariosMensal) * 12;
        var fatorR = rbt12 == 0 ? 0 : folha12 / rbt12;
        var tabela = e.Modo switch
        {
            ModoAnexo.AnexoIII => t.AnexoIII,
            ModoAnexo.AnexoV => t.AnexoV,
            _ => fatorR >= t.Parametros.FatorRMinimo ? t.AnexoIII : t.AnexoV,
        };
        var (faixa, f) = Faixa(tabela.Faixas, rbt12);
        var efetiva = rbt12 == 0 ? f.Aliquota : Math.Max(0, (rbt12 * f.Aliquota - f.Deduzir) / rbt12);
        var das = Arredondar(fat * efetiva);
        if (e.Modo == ModoAnexo.FatorR)
            mem.Add(new("Simples", "Fator R", $"folha 12m {Moeda(folha12)} ÷ RBT12 {Moeda(rbt12)}", Math.Round(fatorR * 100, 2)));
        mem.Add(new("Simples", $"Anexo {tabela.Anexo}, faixa {faixa}", $"nominal {Pct(f.Aliquota)}, parcela a deduzir {Moeda(f.Deduzir)}", Math.Round(efetiva * 100, 4)));
        mem.Add(new("Simples", "DAS do mês", $"{Moeda(fat)} × {Pct(efetiva, 4)}", das));

        // 2. Pró-labore: INSS 11% do sócio (até o teto) e IRRF
        var inss = Arredondar(Math.Min(proLabore, t.Inss.Teto) * t.Inss.AliquotaContribuinteIndividual);
        mem.Add(new("Pró-labore", "INSS do sócio", $"{Pct(t.Inss.AliquotaContribuinteIndividual)} × {Moeda(Math.Min(proLabore, t.Inss.Teto))}" +
            (proLabore > t.Inss.Teto ? " (teto)" : ""), inss));
        var irrf = Irrf(proLabore, inss, e.Dependentes, t.Irrf);
        mem.Add(new("Pró-labore", irrf.UsouSimplificado ? "Desconto simplificado" : "Deduções (INSS + dependentes)",
            irrf.UsouSimplificado ? "maior que as deduções legais" : $"{Moeda(inss)} + {e.Dependentes} × {Moeda(t.Irrf.DeducaoDependente)}", irrf.Deducoes));
        mem.Add(new("Pró-labore", "Base do IRRF", $"{Moeda(proLabore)} − {Moeda(irrf.Deducoes)}", irrf.Base));
        mem.Add(new("Pró-labore", "IRRF pela tabela", irrf.Faixa, irrf.Tabela));
        if (irrf.Redutor > 0) mem.Add(new("Pró-labore", "Redutor da Lei 15.270/2025", irrf.ContaRedutor, irrf.Redutor));
        mem.Add(new("Pró-labore", "IRRF retido", $"{Moeda(irrf.Tabela)} − {Moeda(irrf.Redutor)}", irrf.Imposto));
        var liquidoPl = proLabore - inss - irrf.Imposto;
        mem.Add(new("Pró-labore", "Pró-labore líquido", $"{Moeda(proLabore)} − INSS − IRRF", liquidoPl));

        // 3. Lucro distribuído
        var despesas = e.FolhaFuncionariosMensal + e.OutrasDespesasMensais;
        var lucro = fat - das - proLabore - despesas;
        mem.Add(new("Lucro", "Lucro distribuível", $"{Moeda(fat)} − DAS − pró-labore − despesas {Moeda(despesas)}", lucro));
        var irDiv = lucro > t.Parametros.DividendosLimiteMensal ? Arredondar(lucro * t.Parametros.DividendosAliquota) : 0;
        mem.Add(new("Lucro", "IR sobre dividendos", lucro > t.Parametros.DividendosLimiteMensal
            ? $"{Pct(t.Parametros.DividendosAliquota)} × {Moeda(lucro)} (passou de {Moeda(t.Parametros.DividendosLimiteMensal)})"
            : $"isento até {Moeda(t.Parametros.DividendosLimiteMensal)} no mês", irDiv));
        var lucroLiquido = lucro - irDiv;

        var liquido = liquidoPl + lucroLiquido;
        var impostos = das + inss + irrf.Imposto + irDiv;
        mem.Add(new("Total", "No bolso", "pró-labore líquido + lucro líquido", liquido));
        mem.Add(new("Total", "Impostos", "DAS + INSS + IRRF + IR dividendos", impostos));

        return new CenarioPj(nome, proLabore, tabela.Anexo, Math.Round(fatorR, 4), faixa, f.Aliquota, f.Deduzir, Math.Round(efetiva, 6), das, inss,
            irrf.Deducoes, irrf.UsouSimplificado, irrf.Base, irrf.Tabela, irrf.Redutor, irrf.Imposto, liquidoPl, despesas, lucro, irDiv,
            lucroLiquido, liquido, impostos, Math.Round(impostos / fat, 4), mem);
    }

    public sealed record CalculoIrrf(decimal Deducoes, bool UsouSimplificado, decimal Base, decimal Tabela, string Faixa, decimal Redutor,
                                     string ContaRedutor, decimal Imposto);

    /// <summary>IRRF mensal sobre rendimento do trabalho (pró-labore ou salário), com o redutor de 2026.</summary>
    public static CalculoIrrf Irrf(decimal rendimento, decimal inss, int dependentes, TabelaIrrf t)
    {
        var legais = inss + dependentes * t.DeducaoDependente;
        var simplificado = legais < t.DescontoSimplificado;
        var deducoes = simplificado ? t.DescontoSimplificado : legais;
        var basis = Math.Max(0, rendimento - deducoes);
        var (_, f) = Faixa(t.Faixas, basis);
        var tabela = Math.Max(0, Arredondar(basis * f.Aliquota - f.Deduzir));
        var faixa = f.Aliquota == 0 ? "faixa isenta" : $"{Moeda(basis)} × {Pct(f.Aliquota)} − {Moeda(f.Deduzir)}";

        decimal redutor;
        string conta;
        if (rendimento <= t.RedutorLimiteIsencao)
        {
            redutor = Math.Min(tabela, t.RedutorMaximo);
            conta = $"rendimento até {Moeda(t.RedutorLimiteIsencao)}: imposto zerado";
        }
        else if (rendimento <= t.RedutorLimiteSuperior)
        {
            redutor = Math.Min(tabela, Math.Max(0, Arredondar(t.RedutorConstante - t.RedutorFator * rendimento)));
            conta = $"{Moeda(t.RedutorConstante)} − {t.RedutorFator.ToString("0.######", Br)} × {Moeda(rendimento)}";
        }
        else
        {
            redutor = 0;
            conta = "";
        }
        return new CalculoIrrf(deducoes, simplificado, basis, tabela, faixa, redutor, conta, tabela - redutor);
    }

    private static (int Numero, FaixaProgressiva Faixa) Faixa(IReadOnlyList<FaixaProgressiva> faixas, decimal valor)
    {
        for (var i = 0; i < faixas.Count; i++)
            if (faixas[i].Ate is not { } ate || valor <= ate) return (i + 1, faixas[i]);
        return (faixas.Count, faixas[^1]);
    }

    private static decimal Arredondar(decimal v, bool cima = false) =>
        cima ? Math.Ceiling(v * 100) / 100 : Math.Round(v, 2, MidpointRounding.AwayFromZero);

    private static readonly System.Globalization.CultureInfo Br = new("pt-BR");
    private static string Moeda(decimal v) => v.ToString("C2", Br);
    private static string Pct(decimal v, int casas = 2) => (v * 100).ToString("0." + new string('#', casas), Br) + "%";
}
