namespace FskJornada.Calculo.Ponto;

/// <summary>
/// Apura um período de marcações contra a jornada prevista. Função pura: mesma entrada, mesmo resultado.
/// Regras aplicadas:
/// <list type="bullet">
/// <item>Tolerância (art. 58, §1º da CLT): se cada marcação varia até N min do previsto e a soma do dia até M min,
///       o dia conta como exato. Passou do limite, conta tudo (Súmula 366 do TST).</item>
/// <item>Hora extra: "após horário" (todo minuto depois de X) ou "excedente da carga". Folga = HE útil;
///       DSR e feriado = HE com o percentual de descanso.</item>
/// <item>Adicional noturno (art. 73): minutos entre 22h e 5h (configurável) e hora ficta de 52min30s.</item>
/// <item>Intervalo (art. 71): acima de 6h exige 1h; de 4h a 6h exige 15 min. O que faltar vira "intervalo suprimido"
///       (não se aplica a dia dentro da tolerância).</item>
/// <item>Marcação ímpar: o dia fica inconsistente e sem débito até o ajuste.</item>
/// <item>Ajustes: marcações incluídas contam como as originais; desconsideradas aparecem mas não contam;
///       abono cobre falta e atraso (nunca vira crédito) e falta abonada por inteiro não tira o DSR.</item>
/// <item>Interjornada (art. 66): 11h entre duas jornadas.</item>
/// <item>DSR perdido (Lei 605/49, art. 6º): semana com falta injustificada.</item>
/// </list>
/// Segundos são descartados: a apuração trabalha em minutos inteiros.
/// </summary>
public static class MotorApuracao
{
    /// <summary>Até quantas horas depois da saída prevista uma marcação ainda pertence ao turno que virou a meia-noite.</summary>
    private static readonly TimeSpan FolgaVirada = TimeSpan.FromHours(4);

    public static ResultadoApuracao Apurar(EntradaApuracao entrada)
    {
        var r = entrada.Regras;
        var dias = entrada.Dias.OrderBy(d => d.Data).ToList();
        var porData = dias.ToDictionary(d => d.Data);

        // 1. Cada marcação vai para o dia do turno a que pertence.
        var grupos = dias.ToDictionary(d => d.Data, _ => new List<MarcacaoApurada>());
        foreach (var m in entrada.Marcacoes.Select(m => m with { Local = Truncar(m.Local) }).OrderBy(m => m.Local).ThenBy(m => m.Nsr))
            if (grupos.TryGetValue(DiaDoTurno(m.Local, porData), out var lista)) lista.Add(m);

        // 2. Semanas com falta (perdem o DSR).
        // Falta abonada por inteiro é justificada: não tira o DSR.
        bool EhFalta(DiaPrevisto d) => d.Tipo == TipoDia.Util && d.Previsto is not null && d.NoPeriodo
                                       && d.Data < entrada.Hoje && !grupos[d.Data].Any(m => m.Conta)
                                       && d.Abono(d.Previsto.MinutosPrevistos) < d.Previsto.MinutosPrevistos;
        var semanasComFalta = dias.Where(EhFalta).Select(d => InicioSemana(d.Data)).ToHashSet();

        // 3. Dia a dia.
        var apurados = new List<DiaApurado>(dias.Count);
        var ultimaSaida = entrada.UltimaSaidaAnterior is { } u ? Truncar(u) : (DateTime?)null;
        foreach (var d in dias)
        {
            var dia = ApurarDia(d, grupos[d.Data], r, entrada.Hoje, ultimaSaida, semanasComFalta.Contains(InicioSemana(d.Data)));
            apurados.Add(dia);
            var ativas = dia.Marcacoes.Where(m => m.Conta).ToList();
            if (ativas.Count >= 2) ultimaSaida = ativas[ativas.Count % 2 == 0 ? ^1 : ^2].Local;
        }

        var dsrPerdidos = semanasComFalta.Count;
        return new ResultadoApuracao(apurados, Totalizar(apurados, dsrPerdidos, r));
    }

    private static DiaApurado ApurarDia(DiaPrevisto d, List<MarcacaoApurada> todas, RegrasApuracao r, DateOnly hoje,
                                        DateTime? ultimaSaida, bool semanaComFalta)
    {
        var p = d.Tipo == TipoDia.Util ? d.Previsto : null;
        var previsto = p?.MinutosPrevistos ?? 0;
        var oc = new List<Ocorrencia>();
        // "todas" vai para a tela (desconsideradas aparecem riscadas); o cálculo usa só as que contam.
        var ms = todas.Where(m => m.Conta).ToList();
        var abono = d.Abono(previsto);

        if (!d.NoPeriodo || d.Data > hoje)
            return Vazio(d, todas, SituacaoDia.ForaDoPeriodo, d.NoPeriodo ? previsto : 0, oc);

        foreach (var m in ms.Where(m => m.ForaCerca == true))
            oc.Add(new("fora_cerca", $"Marcação das {m.Local:HH\\:mm} fora da cerca" + (m.DistanciaM is { } dm ? $" ({Distancia(dm)})" : ""), false));
        foreach (var m in ms.Where(m => m.Offline))
            oc.Add(new("offline", $"Marcação das {m.Local:HH\\:mm} feita sem internet (hora do celular)", false));
        foreach (var m in ms.Where(m => m.GpsSimulado == true))
            oc.Add(new("gps_simulado", $"Marcação das {m.Local:HH\\:mm} com localização possivelmente falsa", false));

        if (d.Tipo == TipoDia.Dsr && semanaComFalta)
            oc.Add(new("dsr_perdido", "DSR perdido: falta injustificada na semana (Lei 605/49)", false));

        var emAndamento = d.Data == hoje && (ms.Count % 2 == 1 || ms.Count < (p?.Marcacoes ?? 2));

        if (ms.Count == 0)
        {
            if (p is null) return Vazio(d, todas, SituacaoDia.Descanso, 0, oc);
            if (abono >= previsto)
            {
                oc.Add(new("abono", $"Dia abonado ({Hm(previsto)})", false));
                return new DiaApurado(d.Data, d.Tipo, d.Feriado, SituacaoDia.Abonado, p, todas, previsto, 0, 0, 0, 0, 0, 0, 0, 0, previsto,
                    null, 0, false, oc);
            }
            if (d.Data == hoje) return Vazio(d, todas, SituacaoDia.EmAndamento, previsto, oc);
            var falta = previsto - abono;
            oc.Add(new("falta", abono > 0 ? $"Falta de {Hm(falta)} ({Hm(abono)} abonados)" : "Falta: nenhuma marcação no dia", false));
            return new DiaApurado(d.Data, d.Tipo, d.Feriado, SituacaoDia.Falta, p, todas, previsto, 0, 0, 0, 0, 0, 0, falta, -falta, abono,
                null, 0, false, oc);
        }

        var impar = ms.Count % 2 == 1;
        if (impar && !emAndamento)
            oc.Add(new("marcacao_impar", $"{ms.Count} marcações: falta uma entrada ou saída. Solicite o ajuste.", true));

        var pares = new List<ParTrabalhado>();
        for (var i = 0; i + 1 < ms.Count; i += 2) pares.Add(new(ms[i].Local, ms[i + 1].Local));
        var trabalhado = pares.Sum(x => x.Minutos);

        // Tolerância: só quando as marcações batem uma a uma com o horário previsto.
        var tolerancia = false;
        if (p is not null && !emAndamento && ms.Count == p.Marcacoes)
        {
            var horarios = p.NoDia(d.Data);
            var deltas = ms.Select((m, i) => Math.Abs((int)(m.Local - horarios[i]).TotalMinutes)).ToList();
            tolerancia = deltas.All(x => x <= r.ToleranciaMarcacaoMin) && deltas.Sum() <= r.ToleranciaDiariaMin;
        }

        int heUtil = 0, heDescanso = 0, atraso = 0, saldo = 0;
        if (tolerancia)
        {
            trabalhado = previsto;
        }
        else
        {
            switch (d.Tipo)
            {
                case TipoDia.Util when p is not null:
                    heUtil = r.HoraExtraAposHorario && r.HoraExtraApos is { } apos && !p.ViraODia
                        ? pares.Sum(x => Sobrepor(x.Inicio, x.Fim, d.Data.ToDateTime(apos), DateTime.MaxValue))
                        : Math.Max(0, trabalhado - previsto);
                    break;
                case TipoDia.Dsr or TipoDia.Feriado:
                    heDescanso = trabalhado;
                    break;
                default: // folga, ou dia útil sem horário (colaborador sem jornada não chega aqui)
                    heUtil = trabalhado;
                    break;
            }

            // Dia ímpar fica pendente de ajuste: sem débito nem saldo até a marcação que falta entrar.
            if (p is not null && !emAndamento && !impar)
            {
                var normal = trabalhado - heUtil;
                atraso = Math.Max(0, previsto - normal);
                saldo = normal - previsto;
            }
        }

        // Abono cobre atraso/saída antecipada, nunca vira crédito.
        var abonado = 0;
        if (abono > 0 && atraso > 0)
        {
            abonado = Math.Min(abono, atraso);
            atraso -= abonado;
            saldo += abonado;
            oc.Add(new("abono", $"{Hm(abonado)} abonados", false));
        }

        if (heUtil + heDescanso > 0)
            oc.Add(new("hora_extra", $"Hora extra de {Hm(heUtil + heDescanso)} ({(heDescanso > 0 ? r.PercHeDescanso : r.PercHeUtil)}%)", false));
        if (atraso > 0)
            oc.Add(new("atraso", $"Débito de {Hm(atraso)} (atraso ou saída antecipada)", false));

        var noturno = pares.Sum(x => MinutosNoturnos(x, d.Data, r));
        if (noturno > 0) oc.Add(new("noturno", $"{Hm(noturno)} em horário noturno", false));

        // Intervalo intrajornada (art. 71).
        int? intervalo = pares.Count >= 2 ? (int)(pares[1].Inicio - pares[0].Fim).TotalMinutes : null;
        var suprimido = 0;
        // Dentro da tolerância o dia vale como o previsto, inclusive o intervalo.
        if (!emAndamento && !tolerancia)
        {
            var exigido = trabalhado > 360 ? 60 : trabalhado > 240 ? 15 : 0;
            if (exigido > 0 && (intervalo ?? 0) < exigido)
            {
                suprimido = exigido - (intervalo ?? 0);
                oc.Add(intervalo is null
                    ? new("sem_intervalo", $"Sem intervalo: jornada de {Hm(trabalhado)} exige {Hm(exigido)} (art. 71 da CLT)", false)
                    : new("intervalo_insuficiente", $"Intervalo de {Hm(intervalo.Value)}; o mínimo é {Hm(exigido)} (art. 71 da CLT)", false));
            }
        }

        // Interjornada (art. 66).
        if (ultimaSaida is { } us)
        {
            var descanso = (int)(ms[0].Local - us).TotalMinutes;
            if (descanso >= 0 && descanso < r.InterjornadaMinimaMin)
                oc.Add(new("interjornada", $"Descanso de {Hm(descanso)} desde a última saída; o mínimo é {Hm(r.InterjornadaMinimaMin)} (art. 66 da CLT)", false));
        }

        var situacao = emAndamento ? SituacaoDia.EmAndamento
            : oc.Any(o => o.Inconsistencia) ? SituacaoDia.Inconsistente
            : SituacaoDia.Normal;

        return new DiaApurado(d.Data, d.Tipo, d.Feriado, situacao, p, todas, previsto, trabalhado, heUtil, heDescanso,
            noturno, Ficta(noturno), atraso, 0, saldo, abonado, intervalo, suprimido, tolerancia, oc);
    }

    private static DiaApurado Vazio(DiaPrevisto d, List<MarcacaoApurada> ms, SituacaoDia s, int previsto, List<Ocorrencia> oc) =>
        new(d.Data, d.Tipo, d.Feriado, s, d.Tipo == TipoDia.Util ? d.Previsto : null, ms, previsto, 0, 0, 0, 0, 0, 0, 0, 0, 0, null, 0, false, oc);

    private static TotaisApuracao Totalizar(List<DiaApurado> dias, int dsrPerdidos, RegrasApuracao r)
    {
        var validos = dias.Where(d => d.Situacao != SituacaoDia.ForaDoPeriodo).ToList();
        return new TotaisApuracao(
            MinutosPrevistos: validos.Where(d => d.Situacao != SituacaoDia.EmAndamento).Sum(d => d.MinutosPrevistos),
            MinutosTrabalhados: validos.Sum(d => d.MinutosTrabalhados),
            HeUtil: validos.Sum(d => d.HeUtil),
            HeDescanso: validos.Sum(d => d.HeDescanso),
            Noturno: validos.Sum(d => d.Noturno),
            NoturnoFicto: validos.Sum(d => d.NoturnoFicto),
            Atrasos: validos.Sum(d => d.Atraso),
            FaltasDias: validos.Count(d => d.Situacao == SituacaoDia.Falta),
            FaltasMinutos: validos.Sum(d => d.Falta),
            Saldo: validos.Sum(d => d.Saldo),
            Abonos: validos.Sum(d => d.Abonado),
            IntervaloSuprimido: validos.Sum(d => d.IntervaloSuprimido),
            DsrPerdidos: dsrPerdidos,
            DiasTrabalhados: validos.Count(d => d.MinutosTrabalhados > 0),
            DiasInconsistentes: validos.Count(d => d.Situacao == SituacaoDia.Inconsistente),
            AlertasCerca: validos.Sum(d => d.Ocorrencias.Count(o => o.Codigo == "fora_cerca")),
            PercHeUtil: r.PercHeUtil,
            PercHeDescanso: r.PercHeDescanso,
            PercNoturno: r.PercNoturno);
    }

    // ---------- Apoio ----------

    /// <summary>Marcação de madrugada pertence ao dia anterior quando o turno de ontem vira a meia-noite.</summary>
    private static DateOnly DiaDoTurno(DateTime local, Dictionary<DateOnly, DiaPrevisto> dias)
    {
        var data = DateOnly.FromDateTime(local);
        if (dias.TryGetValue(data.AddDays(-1), out var ontem) && ontem is { Tipo: TipoDia.Util, Previsto: { ViraODia: true } p }
            && local < data.ToDateTime(p.Saida) + FolgaVirada)
            return data.AddDays(-1);
        return data;
    }

    /// <summary>Soma a sobreposição do par com as janelas noturnas da véspera, do dia e do dia seguinte.</summary>
    private static int MinutosNoturnos(ParTrabalhado par, DateOnly dia, RegrasApuracao r)
    {
        var total = 0;
        for (var k = -1; k <= 1; k++)
        {
            var inicio = dia.AddDays(k).ToDateTime(r.InicioNoturno);
            var fim = inicio.Date + r.FimNoturno.ToTimeSpan();
            if (fim <= inicio) fim = fim.AddDays(1);
            total += Sobrepor(par.Inicio, par.Fim, inicio, fim);
        }
        return total;
    }

    /// <summary>Hora noturna reduzida (art. 73, §1º): 52min30s valem 60 min.</summary>
    public static int Ficta(int minutosNoturnos) => (int)Math.Round(minutosNoturnos * 60m / 52.5m, MidpointRounding.AwayFromZero);

    private static int Sobrepor(DateTime a1, DateTime b1, DateTime a2, DateTime b2)
    {
        var ini = a1 > a2 ? a1 : a2;
        var fim = b1 < b2 ? b1 : b2;
        return fim > ini ? (int)(fim - ini).TotalMinutes : 0;
    }

    private static DateTime Truncar(DateTime t) => new(t.Year, t.Month, t.Day, t.Hour, t.Minute, 0, t.Kind);

    private static DateOnly InicioSemana(DateOnly d) => d.AddDays(-(((int)d.DayOfWeek + 6) % 7)); // segunda

    public static string Hm(int minutos) => $"{minutos / 60}h{minutos % 60:00}";

    private static string Distancia(int m) => m >= 1000 ? $"{m / 1000.0:0.0} km".Replace('.', ',') : $"{m} m";
}
