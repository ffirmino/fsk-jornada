using FskJornada.Domain.Comum;

namespace FskJornada.Domain.Ponto;

public enum AbrangenciaFeriado { Nacional = 1, Estadual = 2, Municipal = 3, Empresa = 4 }

/// <summary>Feriado cadastrado pela empresa (estadual, municipal ou próprio). Os nacionais não
/// ficam no banco: são calculados por <see cref="FeriadosNacionais"/>.</summary>
public class Feriado : EntidadeDoTenant
{
    private Feriado() { }

    public Feriado(DateOnly data, string descricao, AbrangenciaFeriado abrangencia, bool recorrente, Guid? estabelecimentoId)
        => Atualizar(data, descricao, abrangencia, recorrente, estabelecimentoId);

    public DateOnly Data { get; private set; }
    public string Descricao { get; private set; } = null!;
    public AbrangenciaFeriado Abrangencia { get; private set; }
    /// <summary>Repete todo ano no mesmo dia e mês (ex.: aniversário da cidade).</summary>
    public bool Recorrente { get; private set; }
    /// <summary>Nulo = vale para todos os estabelecimentos.</summary>
    public Guid? EstabelecimentoId { get; private set; }

    public void Atualizar(DateOnly data, string descricao, AbrangenciaFeriado abrangencia, bool recorrente, Guid? estabelecimentoId)
    {
        if (abrangencia == AbrangenciaFeriado.Nacional)
            throw new DomainException("Feriados nacionais já são calculados pelo sistema.", "feriado_nacional");
        Data = data;
        Descricao = Garantir.Texto(descricao, "Descrição", 120);
        Abrangencia = abrangencia;
        Recorrente = recorrente;
        EstabelecimentoId = estabelecimentoId;
    }

    /// <summary>Data em que cai no ano pedido, ou nulo se não ocorre nele.</summary>
    public DateOnly? NoAno(int ano)
    {
        if (!Recorrente) return Data.Year == ano ? Data : null;
        // 29/02 recorrente cai em 28/02 nos anos não bissextos.
        var dia = Math.Min(Data.Day, DateTime.DaysInMonth(ano, Data.Month));
        return new DateOnly(ano, Data.Month, dia);
    }
}

/// <summary>Feriados nacionais (Lei 662/1949, Lei 6.802/1980 e Lei 14.759/2023). A Sexta-feira
/// Santa depende da Páscoa. Carnaval e Corpus Christi são ponto facultativo, não feriado nacional:
/// a empresa cadastra se adotar.</summary>
public static class FeriadosNacionais
{
    public sealed record Item(DateOnly Data, string Descricao);

    public static IReadOnlyList<Item> Do(int ano)
    {
        var pascoa = Pascoa(ano);
        var lista = new List<Item>
        {
            new(new(ano, 1, 1), "Confraternização Universal"),
            new(pascoa.AddDays(-2), "Sexta-feira Santa"),
            new(new(ano, 4, 21), "Tiradentes"),
            new(new(ano, 5, 1), "Dia do Trabalho"),
            new(new(ano, 9, 7), "Independência do Brasil"),
            new(new(ano, 10, 12), "Nossa Senhora Aparecida"),
            new(new(ano, 11, 2), "Finados"),
            new(new(ano, 11, 15), "Proclamação da República"),
            new(new(ano, 12, 25), "Natal"),
        };
        if (ano >= 2024) lista.Add(new(new(ano, 11, 20), "Dia Nacional de Zumbi e da Consciência Negra"));
        return lista.OrderBy(i => i.Data).ToList();
    }

    /// <summary>Domingo de Páscoa (algoritmo de Meeus/Jones/Butcher, calendário gregoriano).</summary>
    public static DateOnly Pascoa(int ano)
    {
        int a = ano % 19, b = ano / 100, c = ano % 100, d = b / 4, e = b % 4, f = (b + 8) / 25, g = (b - f + 1) / 3;
        int h = (19 * a + b - d - g + 15) % 30, i = c / 4, k = c % 4, l = (32 + 2 * e + 2 * i - h - k) % 7;
        int m = (a + 11 * h + 22 * l) / 451, mes = (h + l - 7 * m + 114) / 31, dia = (h + l - 7 * m + 114) % 31 + 1;
        return new DateOnly(ano, mes, dia);
    }
}
