using static FskJornada.Calculo.Tributario.Formato;

namespace FskJornada.Calculo.Tributario;

/// <summary>Regime tributário do empregador: decide quanto de INSS patronal incide sobre a folha.</summary>
public enum RegimeEmpregador
{
    /// <summary>Simples Nacional, anexos I, II, III e V: a contribuição patronal já está no DAS.</summary>
    Simples = 1,
    /// <summary>Simples Nacional, anexo IV (construção, vigilância, limpeza, advocacia): paga 20% + RAT à parte; terceiros não.</summary>
    SimplesAnexoIV = 2,
    /// <summary>Lucro Presumido ou Real: 20% + RAT × FAP + terceiros.</summary>
    LucroPresumidoOuReal = 3,
}

/// <summary>
/// Simulação de um empregado CLT. Horas extras e noturnas são médias mensais; o DSR sobre elas usa
/// dias úteis e dias de descanso do mês (padrão 25 e 5). Rat/Fap/Terceiros nulos = valores padrão da tabela.
/// </summary>
public sealed record EntradaClt(
    decimal Salario,
    int Dependentes = 0,
    decimal HorasExtras50 = 0,
    decimal HorasExtras100 = 0,
    decimal HorasNoturnas = 0,
    int DivisorHoras = 220,
    int DiasUteis = 25,
    int DiasDescanso = 5,
    decimal ValeTransporteCusto = 0,
    decimal BeneficiosEmpresa = 0,
    decimal OutrosDescontos = 0,
    RegimeEmpregador Regime = RegimeEmpregador.Simples,
    decimal? Rat = null,
    decimal? Fap = null,
    decimal? Terceiros = null);

public sealed record MensalClt(
    decimal Salario, decimal HorasExtras, decimal AdicionalNoturno, decimal Dsr, decimal Bruto, decimal Inss, decimal Irrf, decimal RedutorIrrf,
    decimal DescontoValeTransporte, decimal OutrosDescontos, decimal Liquido, decimal Fgts, decimal AliquotaPatronal, decimal EncargosPatronais,
    decimal Provisao13, decimal ProvisaoFerias, decimal EncargosProvisoes, decimal ValeTransporteEmpresa, decimal Beneficios, decimal CustoEmpresa);

public sealed record AnualClt(
    decimal Salarios, decimal LiquidoSalarios, decimal FeriasBruto, decimal FeriasInss, decimal FeriasIrrf, decimal FeriasLiquido,
    decimal DecimoBruto, decimal DecimoInss, decimal DecimoIrrf, decimal DecimoLiquido, decimal Fgts, decimal Beneficios,
    decimal LiquidoTotal, decimal PacoteTotal, decimal ImpostosEmpregado, decimal CustoEmpresa, decimal EncargosEmpresa);

public sealed record ResultadoClt(MensalClt Mensal, AnualClt Anual, IReadOnlyList<LinhaMemoria> Memoria, IReadOnlyList<string> Avisos);

/// <summary>
/// Calculadora CLT. Função pura.
/// Mês: bruto = salário + horas extras + adicional noturno + DSR sobre os variáveis; INSS progressivo e IRRF com o redutor de 2026.
/// Ano: 11 salários + férias (bruto + 1/3, tributadas no mês) + 13º (tributação exclusiva, também com o redutor) + FGTS de 8%.
/// Custo da empresa: bruto, FGTS, INSS patronal conforme o regime, provisões de 13º e férias com os mesmos encargos,
/// a parte do vale-transporte que a empresa paga e os benefícios.
/// </summary>
public static class CalculadoraClt
{
    public static ResultadoClt Calcular(EntradaClt e, TabelasVigentes t)
    {
        if (e.Salario <= 0) throw new ArgumentException("Informe o salário.", nameof(e));
        var p = t.Trabalho;
        var mem = new List<LinhaMemoria>();
        var avisos = new List<string>();

        // 1. Bruto do mês
        var hora = e.Salario / e.DivisorHoras;
        var he = Arredondar(hora * 1.5m * e.HorasExtras50 + hora * 2m * e.HorasExtras100);
        var noturno = Arredondar(hora * p.AdicionalNoturno * e.HorasNoturnas);
        var variaveis = he + noturno;
        var dsr = e.DiasUteis > 0 ? Arredondar(variaveis / e.DiasUteis * e.DiasDescanso) : 0;
        var bruto = e.Salario + variaveis + dsr;
        mem.Add(new("Mês", "Salário", "", e.Salario));
        if (he > 0)
            mem.Add(new("Mês", "Horas extras", $"hora {Moeda(Arredondar(hora))} (÷ {e.DivisorHoras}) × ({Num(e.HorasExtras50)} h × 1,5 + {Num(e.HorasExtras100)} h × 2)", he));
        if (noturno > 0)
            mem.Add(new("Mês", "Adicional noturno", $"{Num(e.HorasNoturnas)} h × {Pct(p.AdicionalNoturno)} da hora", noturno));
        if (dsr > 0)
            mem.Add(new("Mês", "DSR sobre horas extras e noturnas", $"{Moeda(variaveis)} ÷ {e.DiasUteis} dias úteis × {e.DiasDescanso} de descanso", dsr));
        mem.Add(new("Mês", "Salário bruto", "salário + variáveis + DSR", bruto));

        // 2. Descontos do empregado
        var inss = Previdencia.InssEmpregado(bruto, t.Inss);
        mem.Add(new("Descontos", "INSS", "progressivo por faixa" + (bruto > t.Inss.Teto ? $", limitado ao teto de {Moeda(t.Inss.Teto)}" : ""), inss));
        var ir = CalculadoraPj.Irrf(bruto, inss, e.Dependentes, t.Irrf);
        mem.Add(new("Descontos", "Base do IRRF", ir.UsouSimplificado
            ? $"{Moeda(bruto)} − desconto simplificado {Moeda(ir.Deducoes)}"
            : $"{Moeda(bruto)} − INSS − {e.Dependentes} dependente(s)", ir.Base));
        if (ir.Redutor > 0) mem.Add(new("Descontos", "Redutor da Lei 15.270/2025", ir.ContaRedutor, ir.Redutor));
        mem.Add(new("Descontos", "IRRF", ir.Tabela > 0 ? $"{ir.Faixa}, menos o redutor" : "faixa isenta", ir.Imposto));
        var descontoVt = Arredondar(Math.Min(e.ValeTransporteCusto, e.Salario * p.LimiteDescontoValeTransporte));
        if (descontoVt > 0)
            mem.Add(new("Descontos", "Vale-transporte", $"até {Pct(p.LimiteDescontoValeTransporte)} do salário, limitado ao custo {Moeda(e.ValeTransporteCusto)}", descontoVt));
        if (e.OutrosDescontos > 0) mem.Add(new("Descontos", "Outros descontos", "informado", e.OutrosDescontos));
        var liquido = bruto - inss - ir.Imposto - descontoVt - e.OutrosDescontos;
        mem.Add(new("Descontos", "Líquido do mês", "bruto − descontos", liquido));

        // 3. Custo da empresa no mês
        var rat = (e.Rat ?? p.RatPadrao) * (e.Fap ?? p.FapPadrao);
        var aliquotaPatronal = e.Regime switch
        {
            RegimeEmpregador.Simples => 0m,
            RegimeEmpregador.SimplesAnexoIV => p.InssPatronal + rat,
            _ => p.InssPatronal + rat + (e.Terceiros ?? p.TerceirosPadrao),
        };
        var encargo = p.Fgts + aliquotaPatronal;
        var fgts = Arredondar(bruto * p.Fgts);
        var patronal = Arredondar(bruto * aliquotaPatronal);
        var prov13 = Arredondar(bruto / 12);
        // Só o 1/3 constitucional: o salário do mês de férias já está nos 12 salários mensais.
        // Provisionar férias + 1/3 inteiras contaria esse mês duas vezes (custo mensal × 12 ≠ custo anual).
        var provFerias = Arredondar(bruto / 3 / 12);
        var encProv = Arredondar((prov13 + provFerias) * encargo);
        var vtEmpresa = Math.Max(0, e.ValeTransporteCusto - descontoVt);
        var custo = bruto + fgts + patronal + prov13 + provFerias + encProv + vtEmpresa + e.BeneficiosEmpresa;
        mem.Add(new("Empresa", "FGTS", $"{Pct(p.Fgts)} × {Moeda(bruto)}", fgts));
        mem.Add(new("Empresa", "INSS patronal, RAT e terceiros", e.Regime == RegimeEmpregador.Simples
            ? "Simples Nacional: já incluído no DAS"
            : $"{Pct(aliquotaPatronal, 3)} × {Moeda(bruto)}", patronal));
        mem.Add(new("Empresa", "Provisão de 13º", "bruto ÷ 12", prov13));
        mem.Add(new("Empresa", "Provisão de 1/3 de férias", "bruto ÷ 3 ÷ 12 (o salário das férias já está no mês)", provFerias));
        mem.Add(new("Empresa", "Encargos sobre as provisões", $"{Pct(encargo, 3)} × {Moeda(prov13 + provFerias)}", encProv));
        if (vtEmpresa > 0) mem.Add(new("Empresa", "Vale-transporte pago pela empresa", $"custo {Moeda(e.ValeTransporteCusto)} − desconto", vtEmpresa));
        if (e.BeneficiosEmpresa > 0) mem.Add(new("Empresa", "Benefícios (VR, VA, saúde…)", "informado, sem encargos", e.BeneficiosEmpresa));
        mem.Add(new("Empresa", "Custo mensal da empresa", "soma acima", custo));

        var mensal = new MensalClt(e.Salario, he, noturno, dsr, bruto, inss, ir.Imposto, ir.Redutor, descontoVt, e.OutrosDescontos, liquido,
            fgts, aliquotaPatronal, patronal, prov13, provFerias, encProv, vtEmpresa, e.BeneficiosEmpresa, custo);

        // 4. Ano: 11 meses de salário, 1 de férias e o 13º
        var feriasBruto = Arredondar(bruto * 4 / 3);
        var feriasInss = Previdencia.InssEmpregado(feriasBruto, t.Inss);
        var feriasIr = CalculadoraPj.Irrf(feriasBruto, feriasInss, e.Dependentes, t.Irrf).Imposto;
        var feriasLiq = feriasBruto - feriasInss - feriasIr;
        var decimo = bruto;
        var decimoInss = Previdencia.InssEmpregado(decimo, t.Inss);
        var decimoIr = CalculadoraPj.Irrf(decimo, decimoInss, e.Dependentes, t.Irrf).Imposto;
        var decimoLiq = decimo - decimoInss - decimoIr;
        var liquidoSalarios = 11 * liquido;
        var fgtsAno = Arredondar(bruto * p.Fgts * (13m + 1m / 3));
        var beneficiosAno = 12 * e.BeneficiosEmpresa;
        var liquidoAno = liquidoSalarios + feriasLiq + decimoLiq;
        var impostosAno = 11 * (inss + ir.Imposto) + feriasInss + feriasIr + decimoInss + decimoIr;
        var patronalAno = Arredondar((12 * bruto + decimo + feriasBruto - bruto) * aliquotaPatronal);
        var custoAno = 12 * bruto + decimo + (feriasBruto - bruto) + fgtsAno + patronalAno + 11 * vtEmpresa + beneficiosAno;

        mem.Add(new("Ano", "11 salários líquidos", $"11 × {Moeda(liquido)}", liquidoSalarios));
        mem.Add(new("Ano", "Férias + 1/3", $"{Moeda(feriasBruto)} − INSS {Moeda(feriasInss)} − IRRF {Moeda(feriasIr)}", feriasLiq));
        mem.Add(new("Ano", "13º salário", $"{Moeda(decimo)} − INSS {Moeda(decimoInss)} − IRRF exclusivo {Moeda(decimoIr)}", decimoLiq));
        mem.Add(new("Ano", "FGTS depositado", $"{Pct(p.Fgts)} × bruto × 13⅓", fgtsAno));
        if (beneficiosAno > 0) mem.Add(new("Ano", "Benefícios", $"12 × {Moeda(e.BeneficiosEmpresa)}", beneficiosAno));
        mem.Add(new("Ano", "Pacote anual do empregado", "líquido + FGTS + benefícios", liquidoAno + fgtsAno + beneficiosAno));
        mem.Add(new("Ano", "Custo anual da empresa", "12 brutos + 13º + 1/3 de férias + FGTS + patronal + VT + benefícios", custoAno));

        var anual = new AnualClt(12 * bruto, liquidoSalarios, feriasBruto, feriasInss, feriasIr, feriasLiq, decimo, decimoInss, decimoIr, decimoLiq,
            fgtsAno, beneficiosAno, liquidoAno, liquidoAno + fgtsAno + beneficiosAno, impostosAno, custoAno, fgtsAno + patronalAno);

        if (e.Salario < t.Inss.SalarioMinimo)
            avisos.Add($"Salário abaixo do mínimo nacional ({Moeda(t.Inss.SalarioMinimo)}), salvo jornada parcial proporcional.");
        if (e.HorasExtras50 + e.HorasExtras100 > 44)
            avisos.Add("Mais de 2 horas extras por dia em média (CLT, art. 59): confira o acordo de compensação.");
        if (e.Regime == RegimeEmpregador.Simples)
            avisos.Add("Empresa do Simples (anexos I, II, III ou V): o INSS patronal já está no DAS e não entra no custo da folha.");
        avisos.Add("Não inclui multa de 40% do FGTS nem aviso prévio em caso de demissão sem justa causa.");

        return new ResultadoClt(mensal, anual, mem, avisos);
    }
}
