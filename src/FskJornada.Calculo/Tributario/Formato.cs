using System.Globalization;

namespace FskJornada.Calculo.Tributario;

/// <summary>Arredondamento e textos da memória de cálculo, iguais em todas as calculadoras.</summary>
internal static class Formato
{
    public static readonly CultureInfo Br = new("pt-BR");

    public static decimal Arredondar(decimal v) => Math.Round(v, 2, MidpointRounding.AwayFromZero);
    public static string Moeda(decimal v) => v.ToString("C2", Br);
    public static string Pct(decimal v, int casas = 2) => (v * 100).ToString("0." + new string('#', casas), Br) + "%";
    public static string Num(decimal v) => v.ToString("0.##", Br);
}

/// <summary>Contribuições previdenciárias que mais de uma calculadora usa.</summary>
public static class Previdencia
{
    /// <summary>
    /// INSS do empregado: cada faixa da tabela progressiva incide só sobre a parte do salário dentro dela, até o teto.
    /// Arredonda uma vez no fim (como a tabela com "parcela a deduzir": R$ 3.000 → R$ 248,60).
    /// </summary>
    public static decimal InssEmpregado(decimal salario, TabelaInss t)
    {
        decimal total = 0, piso = 0;
        foreach (var f in t.FaixasEmpregado)
        {
            var topo = Math.Min(salario, f.Ate ?? salario);
            if (topo > piso) total += (topo - piso) * f.Aliquota;
            piso = f.Ate ?? piso;
            if (salario <= piso) break;
        }
        return Formato.Arredondar(total);
    }
}
