namespace FskJornada.Calculo.Ponto;

/// <summary>Como o dia conta para a apuração.</summary>
public enum TipoDia { Util = 1, Folga = 2, Dsr = 3, Feriado = 4 }

/// <summary>Situação do dia no espelho.</summary>
public enum SituacaoDia
{
    /// <summary>Dia fechado e sem pendências.</summary>
    Normal = 1,
    /// <summary>Dia útil sem nenhuma marcação.</summary>
    Falta = 2,
    /// <summary>Tem inconsistência que precisa de ajuste (marcação ímpar, intervalo, interjornada).</summary>
    Inconsistente = 3,
    /// <summary>Folga, DSR ou feriado sem trabalho.</summary>
    Descanso = 4,
    /// <summary>Hoje: ainda em andamento, sem débito calculado.</summary>
    EmAndamento = 5,
    /// <summary>Data futura ou anterior à admissão / posterior ao desligamento.</summary>
    ForaDoPeriodo = 6,
    /// <summary>Falta coberta por abono (atestado, folga concedida…).</summary>
    Abonado = 7,
}

/// <summary>De onde vem a marcação no espelho.</summary>
public enum OrigemMarcacao
{
    /// <summary>Registrada no relógio (imutável).</summary>
    Original = 1,
    /// <summary>Incluída por ajuste aprovado.</summary>
    Incluida = 2,
    /// <summary>Original retirada do cálculo por ajuste aprovado (aparece riscada).</summary>
    Desconsiderada = 3,
}

/// <summary>Horário previsto de um dia útil. Saída menor que a entrada = turno que vira a meia-noite.</summary>
public sealed record HorarioPrevisto(TimeOnly Entrada, TimeOnly? SaidaIntervalo, TimeOnly? RetornoIntervalo, TimeOnly Saida)
{
    public bool TemIntervalo => SaidaIntervalo is not null && RetornoIntervalo is not null;
    public bool ViraODia => Saida <= Entrada;
    public int Marcacoes => TemIntervalo ? 4 : 2;

    /// <summary>Os horários previstos como data e hora reais, a partir do dia informado.</summary>
    public IReadOnlyList<DateTime> NoDia(DateOnly dia)
    {
        var horas = TemIntervalo ? new[] { Entrada, SaidaIntervalo!.Value, RetornoIntervalo!.Value, Saida } : new[] { Entrada, Saida };
        var lista = new List<DateTime>(horas.Length);
        var atual = dia.ToDateTime(horas[0]);
        lista.Add(atual);
        for (var i = 1; i < horas.Length; i++)
        {
            var prox = atual.Date + horas[i].ToTimeSpan();
            if (prox <= atual) prox = prox.AddDays(1);
            lista.Add(prox);
            atual = prox;
        }
        return lista;
    }

    public int MinutosPrevistos
    {
        get
        {
            var h = NoDia(DateOnly.MinValue.AddDays(1));
            var total = 0;
            for (var i = 0; i + 1 < h.Count; i += 2) total += (int)(h[i + 1] - h[i]).TotalMinutes;
            return total;
        }
    }
}

/// <summary>Parâmetros da jornada que mexem na apuração.</summary>
public sealed record RegrasApuracao(
    int ToleranciaMarcacaoMin = 5,
    int ToleranciaDiariaMin = 10,
    bool HoraExtraAposHorario = true,
    TimeOnly? HoraExtraApos = null,
    int PercHeUtil = 50,
    int PercHeDescanso = 100,
    TimeOnly? NoturnoInicio = null,
    TimeOnly? NoturnoFim = null,
    int PercNoturno = 20,
    int InterjornadaMinimaMin = 11 * 60)
{
    public TimeOnly InicioNoturno => NoturnoInicio ?? new TimeOnly(22, 0);
    public TimeOnly FimNoturno => NoturnoFim ?? new TimeOnly(5, 0);
}

/// <summary>Uma marcação já em hora local da empresa. <paramref name="AguardandoHomologacao"/>: vem de ajuste aprovado pelo gestor e ainda não homologado pelo RH.</summary>
public sealed record MarcacaoApurada(DateTime Local, long Nsr = 0, bool? ForaCerca = null, int? DistanciaM = null,
                                     OrigemMarcacao Origem = OrigemMarcacao.Original, Guid? Id = null, Guid? AjusteId = null,
                                     bool AguardandoHomologacao = false, bool Offline = false, bool? GpsSimulado = null,
                                     bool Selfie = false)
{
    public bool Conta => Origem != OrigemMarcacao.Desconsiderada;
}

/// <summary>Um dia do período. <paramref name="Previsto"/> só existe em dia útil.
/// Abono: minutos abonados (atraso/falta), ou o dia inteiro.</summary>
public sealed record DiaPrevisto(DateOnly Data, TipoDia Tipo, HorarioPrevisto? Previsto = null, string? Feriado = null, bool NoPeriodo = true,
                                 int AbonoMinutos = 0, bool AbonoDiaInteiro = false)
{
    public int Abono(int previsto) => AbonoDiaInteiro ? previsto : Math.Min(AbonoMinutos, previsto);
}

public sealed record EntradaApuracao(
    RegrasApuracao Regras,
    IReadOnlyList<DiaPrevisto> Dias,
    IReadOnlyList<MarcacaoApurada> Marcacoes,
    DateOnly Hoje,
    /// <summary>Última marcação de saída antes do período (para conferir a interjornada do primeiro dia).</summary>
    DateTime? UltimaSaidaAnterior = null);

public sealed record Ocorrencia(string Codigo, string Descricao, bool Inconsistencia);

public sealed record ParTrabalhado(DateTime Inicio, DateTime Fim)
{
    public int Minutos => (int)(Fim - Inicio).TotalMinutes;
}

public sealed record DiaApurado(
    DateOnly Data,
    TipoDia Tipo,
    string? Feriado,
    SituacaoDia Situacao,
    HorarioPrevisto? Previsto,
    IReadOnlyList<MarcacaoApurada> Marcacoes,
    int MinutosPrevistos,
    int MinutosTrabalhados,
    int HeUtil,
    int HeDescanso,
    int Noturno,
    int NoturnoFicto,
    int Atraso,
    int Falta,
    int Saldo,
    int Abonado,
    int? Intervalo,
    int IntervaloSuprimido,
    bool ToleranciaAplicada,
    IReadOnlyList<Ocorrencia> Ocorrencias);

public sealed record TotaisApuracao(
    int MinutosPrevistos,
    int MinutosTrabalhados,
    int HeUtil,
    int HeDescanso,
    int Noturno,
    int NoturnoFicto,
    int Atrasos,
    int FaltasDias,
    int FaltasMinutos,
    int Saldo,
    int Abonos,
    int IntervaloSuprimido,
    int DsrPerdidos,
    int DiasTrabalhados,
    int DiasInconsistentes,
    int AlertasCerca,
    int PercHeUtil,
    int PercHeDescanso,
    int PercNoturno);

public sealed record ResultadoApuracao(IReadOnlyList<DiaApurado> Dias, TotaisApuracao Totais);
