using FskJornada.Domain.Comum;

namespace FskJornada.Domain.Ponto;

public enum ModoHoraExtra { AposHorario = 1, ExcedenteCarga = 2 }

/// <summary>Horário de um dia da semana. Sem entrada = folga. Saída menor que a entrada
/// significa que o turno atravessa a meia-noite.</summary>
public sealed class JornadaDia
{
    private JornadaDia() { }

    public JornadaDia(DayOfWeek diaSemana, TimeOnly? entrada, TimeOnly? saidaAlmoco, TimeOnly? retornoAlmoco, TimeOnly? saida, bool dsr = false)
    {
        (DiaSemana, Entrada, SaidaAlmoco, RetornoAlmoco, Saida, Dsr) = (diaSemana, entrada, saidaAlmoco, retornoAlmoco, saida, dsr);
    }

    public static JornadaDia Folga(DayOfWeek dia, bool dsr = false) => new(dia, null, null, null, null, dsr);

    public DayOfWeek DiaSemana { get; private set; }
    public TimeOnly? Entrada { get; private set; }
    public TimeOnly? SaidaAlmoco { get; private set; }
    public TimeOnly? RetornoAlmoco { get; private set; }
    public TimeOnly? Saida { get; private set; }
    public bool Dsr { get; private set; }

    public bool EhFolga => Entrada is null;
    public bool TemIntervalo => SaidaAlmoco is not null;

    /// <summary>Minutos previstos de trabalho (sem o intervalo).</summary>
    public int MinutosPrevistos => EhFolga ? 0
        : TemIntervalo ? Minutos(Entrada!.Value, SaidaAlmoco!.Value) + Minutos(RetornoAlmoco!.Value, Saida!.Value)
        : Minutos(Entrada!.Value, Saida!.Value);

    public int MinutosIntervalo => TemIntervalo ? Minutos(SaidaAlmoco!.Value, RetornoAlmoco!.Value) : 0;

    /// <summary>Do início do turno até a saída, contando a virada da meia-noite.</summary>
    public int MinutosDoTurno => EhFolga ? 0 : Minutos(Entrada!.Value, Saida!.Value);

    internal static int Minutos(TimeOnly de, TimeOnly ate)
    {
        var m = (int)(ate - de).TotalMinutes; // TimeOnly já dá a diferença circular (23:00 → 02:00 = 3h)
        return m;
    }

    internal void Validar()
    {
        var nome = NomeDia(DiaSemana);
        if (EhFolga)
        {
            if (SaidaAlmoco is not null || RetornoAlmoco is not null || Saida is not null)
                throw new DomainException($"{nome}: dia de folga não tem horários.", "jornada_dia_invalido");
            return;
        }
        if (Saida is null)
            throw new DomainException($"{nome}: informe a saída.", "jornada_dia_invalido");
        if ((SaidaAlmoco is null) != (RetornoAlmoco is null))
            throw new DomainException($"{nome}: informe a saída e o retorno do intervalo, ou nenhum dos dois.", "jornada_dia_invalido");
        if (Dsr)
            throw new DomainException($"{nome}: o descanso semanal (DSR) precisa ser um dia de folga.", "dsr_invalido");
        if (Entrada == Saida)
            throw new DomainException($"{nome}: entrada e saída iguais.", "jornada_dia_invalido");

        if (TemIntervalo)
        {
            // Os quatro horários precisam estar em ordem dentro do turno (com no máximo uma virada de dia).
            var ate1 = Minutos(Entrada!.Value, SaidaAlmoco!.Value);
            var ate2 = Minutos(Entrada.Value, RetornoAlmoco!.Value);
            if (ate1 <= 0 || ate2 <= ate1 || MinutosDoTurno <= ate2)
                throw new DomainException($"{nome}: os horários precisam seguir a ordem entrada → saída intervalo → retorno → saída.", "jornada_ordem");
        }

        if (MinutosPrevistos > 600)
            throw new DomainException($"{nome}: a jornada prevista passa de 10 horas (8h + 2h extras, art. 59 da CLT).", "jornada_diaria_excedida");
        if (MinutosPrevistos > 360 && MinutosIntervalo < 60)
            throw new DomainException($"{nome}: jornada acima de 6 horas exige intervalo de pelo menos 1 hora (art. 71 da CLT).", "intervalo_insuficiente");
    }

    internal static string NomeDia(DayOfWeek d) => d switch
    {
        DayOfWeek.Sunday => "Domingo", DayOfWeek.Monday => "Segunda", DayOfWeek.Tuesday => "Terça",
        DayOfWeek.Wednesday => "Quarta", DayOfWeek.Thursday => "Quinta", DayOfWeek.Friday => "Sexta", _ => "Sábado",
    };
}

public sealed record ParametrosJornada(
    int ToleranciaMarcacaoMin = 5,
    int ToleranciaDiariaMin = 10,
    ModoHoraExtra ModoHoraExtra = ModoHoraExtra.AposHorario,
    TimeOnly? HoraExtraApos = null,
    int PercHeUtil = 50,
    int PercHeDomingoFeriado = 100,
    TimeOnly? NoturnoInicio = null,
    TimeOnly? NoturnoFim = null,
    int PercNoturno = 20,
    bool UsaBancoHoras = false);

/// <summary>Jornada semanal contratual. As regras que a CLT impõe ao horário previsto são
/// validadas aqui; as que dependem das marcações (HE, noturno, DSR) ficam no motor de cálculo.</summary>
public class Jornada : EntidadeDoTenant
{
    public const int LimiteSemanalMin = 44 * 60; // art. 7º, XIII da Constituição

    private Jornada() { }

    public Jornada(string nome, IEnumerable<JornadaDia> dias, ParametrosJornada parametros) => Definir(nome, dias, parametros);

    public string Nome { get; private set; } = null!;
    public List<JornadaDia> Dias { get; private set; } = [];
    public int CargaSemanalMin { get; private set; }
    public int ToleranciaMarcacaoMin { get; private set; }
    public int ToleranciaDiariaMin { get; private set; }
    public ModoHoraExtra ModoHoraExtra { get; private set; }
    /// <summary>Com <see cref="ModoHoraExtra.AposHorario"/>: todo minuto trabalhado depois deste horário é HE.</summary>
    public TimeOnly? HoraExtraApos { get; private set; }
    public int PercHeUtil { get; private set; }
    public int PercHeDomingoFeriado { get; private set; }
    public TimeOnly NoturnoInicio { get; private set; }
    public TimeOnly NoturnoFim { get; private set; }
    public int PercNoturno { get; private set; }
    public bool UsaBancoHoras { get; private set; }
    public bool Ativo { get; private set; } = true;

    public JornadaDia Dia(DayOfWeek d) => Dias.First(x => x.DiaSemana == d);

    public void Desativar() => Ativo = false;
    public void Reativar() => Ativo = true;

    public void Definir(string nome, IEnumerable<JornadaDia> dias, ParametrosJornada p)
    {
        var lista = dias.OrderBy(d => ((int)d.DiaSemana + 6) % 7).ToList(); // segunda primeiro
        if (lista.Count != 7 || lista.Select(d => d.DiaSemana).Distinct().Count() != 7)
            throw new DomainException("Informe os 7 dias da semana, cada um uma vez.", "jornada_dias");
        lista.ForEach(d => d.Validar());
        if (!lista.Any(d => d.Dsr))
            throw new DomainException("Marque ao menos um dia de descanso semanal remunerado (DSR).", "dsr_obrigatorio");

        var semanal = lista.Sum(d => d.MinutosPrevistos);
        if (semanal == 0)
            throw new DomainException("A jornada precisa ter ao menos um dia de trabalho.", "jornada_vazia");
        if (semanal > LimiteSemanalMin)
            throw new DomainException($"A carga semanal ({semanal / 60}h{semanal % 60:00}) passa de 44 horas.", "jornada_semanal_excedida");

        if (p.ToleranciaMarcacaoMin is < 0 or > 5 || p.ToleranciaDiariaMin is < 0 or > 10 || p.ToleranciaMarcacaoMin > p.ToleranciaDiariaMin)
            throw new DomainException("Tolerância: até 5 minutos por marcação e 10 por dia (art. 58, §1º da CLT).", "tolerancia_invalida");
        if (p.PercHeUtil < 50 || p.PercHeDomingoFeriado < 50)
            throw new DomainException("O adicional de hora extra é de no mínimo 50% (art. 7º, XVI da Constituição).", "percentual_he_invalido");
        if (p.PercNoturno < 20)
            throw new DomainException("O adicional noturno urbano é de no mínimo 20% (art. 73 da CLT).", "percentual_noturno_invalido");
        if (p.ModoHoraExtra == ModoHoraExtra.AposHorario && p.HoraExtraApos is null)
            throw new DomainException("Informe a partir de que horário conta hora extra.", "hora_extra_apos_obrigatoria");

        Nome = Garantir.Texto(nome, "Nome", 120);
        Dias = lista;
        CargaSemanalMin = semanal;
        ToleranciaMarcacaoMin = p.ToleranciaMarcacaoMin;
        ToleranciaDiariaMin = p.ToleranciaDiariaMin;
        ModoHoraExtra = p.ModoHoraExtra;
        HoraExtraApos = p.ModoHoraExtra == ModoHoraExtra.AposHorario ? p.HoraExtraApos : null;
        PercHeUtil = p.PercHeUtil;
        PercHeDomingoFeriado = p.PercHeDomingoFeriado;
        NoturnoInicio = p.NoturnoInicio ?? new TimeOnly(22, 0);
        NoturnoFim = p.NoturnoFim ?? new TimeOnly(5, 0);
        PercNoturno = p.PercNoturno;
        UsaBancoHoras = p.UsaBancoHoras;
    }

    /// <summary>Modelo comum: seg a sex 8h–17h48 com 1h de almoço (44h), sábado folga, domingo DSR.</summary>
    public static Jornada Comercial(string nome = "Comercial 44h (seg a sex)")
    {
        JornadaDia Util(DayOfWeek d) => new(d, new(8, 0), new(12, 0), new(13, 0), new(17, 48));
        return new Jornada(nome,
            [Util(DayOfWeek.Monday), Util(DayOfWeek.Tuesday), Util(DayOfWeek.Wednesday), Util(DayOfWeek.Thursday),
             Util(DayOfWeek.Friday), JornadaDia.Folga(DayOfWeek.Saturday), JornadaDia.Folga(DayOfWeek.Sunday, dsr: true)],
            new ParametrosJornada(HoraExtraApos: new TimeOnly(18, 0)));
    }
}
