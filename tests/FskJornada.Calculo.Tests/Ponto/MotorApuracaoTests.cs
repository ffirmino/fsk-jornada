using FskJornada.Calculo.Ponto;

namespace FskJornada.Calculo.Tests.Ponto;

/// <summary>Casos tabelados do motor. Jornada comercial: 08:00–12:00 · 13:00–17:48 (528 min), HE após 18h.
/// Novembro/2026: dia 2 é segunda (e feriado de Finados), 9 é segunda comum, 14 sábado, 15 domingo.</summary>
public class MotorApuracaoTests
{
    private static readonly HorarioPrevisto Comercial = new(new(8, 0), new(12, 0), new(13, 0), new(17, 48));
    private static readonly RegrasApuracao Regras = new(HoraExtraApos: new TimeOnly(18, 0));
    private static readonly DateOnly Segunda = new(2026, 11, 9);
    private static readonly DateOnly Hoje = new(2026, 12, 1);

    private static DateTime H(DateOnly d, string hhmm) => d.ToDateTime(TimeOnly.Parse(hhmm));

    private static DiaApurado UmDia(DateOnly dia, TipoDia tipo, string[] horas, RegrasApuracao? regras = null,
                                    HorarioPrevisto? previsto = null, DateTime? ultimaSaida = null, DateOnly? hoje = null)
    {
        var p = tipo == TipoDia.Util ? previsto ?? Comercial : null;
        var r = MotorApuracao.Apurar(new EntradaApuracao(regras ?? Regras, [new DiaPrevisto(dia, tipo, p)],
            horas.Select((h, i) => new MarcacaoApurada(H(dia, h), i + 1)).ToList(), hoje ?? Hoje, ultimaSaida));
        return r.Dias.Single();
    }

    [Fact]
    public void Dia_exato_conta_528_minutos_sem_saldo()
    {
        var d = UmDia(Segunda, TipoDia.Util, ["08:00", "12:00", "13:00", "17:48"]);
        Assert.Equal((528, 528, 0, 0, 0), (d.MinutosPrevistos, d.MinutosTrabalhados, d.Saldo, d.Atraso, d.HeUtil));
        Assert.Equal(SituacaoDia.Normal, d.Situacao);
        Assert.Equal(60, d.Intervalo);
    }

    [Theory]
    [InlineData("08:04", "12:00", "13:00", "17:50", true, 528, 0)]   // 4 + 2 = 6 min: dentro
    [InlineData("08:05", "12:00", "13:00", "17:43", true, 528, 0)]   // 5 + 5 = 10 min: no limite
    [InlineData("08:07", "12:00", "13:00", "17:48", false, 521, 7)]  // 7 > 5 por marcação: conta tudo
    [InlineData("08:04", "11:56", "13:04", "17:48", false, 516, 12)] // 4+4+4 = 12 > 10 no dia: conta tudo
    public void Tolerancia_do_art_58(string e, string si, string ri, string s, bool aplicada, int trabalhado, int atraso)
    {
        var d = UmDia(Segunda, TipoDia.Util, [e, si, ri, s]);
        Assert.Equal((aplicada, trabalhado, atraso), (d.ToleranciaAplicada, d.MinutosTrabalhados, d.Atraso));
    }

    [Fact]
    public void Hora_extra_apos_18h_conta_so_o_que_passa_das_18()
    {
        var d = UmDia(Segunda, TipoDia.Util, ["08:00", "12:00", "13:00", "19:30"]);
        Assert.Equal(630, d.MinutosTrabalhados);
        Assert.Equal(90, d.HeUtil);          // 18:00 → 19:30
        Assert.Equal(12, d.Saldo);           // 17:48 → 18:00 fica como crédito normal
        Assert.Contains(d.Ocorrencias, o => o.Codigo == "hora_extra");
    }

    [Fact]
    public void Hora_extra_por_excedente_da_carga()
    {
        var d = UmDia(Segunda, TipoDia.Util, ["08:00", "12:00", "13:00", "19:30"], Regras with { HoraExtraAposHorario = false });
        Assert.Equal((102, 0, 0), (d.HeUtil, d.Saldo, d.Atraso));
    }

    [Fact]
    public void Chegar_cedo_no_modo_apos_horario_vira_credito_e_compensa_atraso_na_saida()
    {
        var d = UmDia(Segunda, TipoDia.Util, ["07:30", "12:00", "13:00", "17:30"]);
        Assert.Equal((0, 0, 12), (d.HeUtil, d.Atraso, d.Saldo)); // +30 cedo, −18 na saída
    }

    [Theory]
    [InlineData(TipoDia.Dsr)]
    [InlineData(TipoDia.Feriado)]
    public void Trabalho_em_DSR_ou_feriado_e_todo_hora_extra_de_descanso(TipoDia tipo)
    {
        var d = UmDia(new DateOnly(2026, 11, 15), tipo, ["08:00", "12:00"]);
        Assert.Equal((240, 0, 240, 0), (d.MinutosTrabalhados, d.HeUtil, d.HeDescanso, d.Saldo));
    }

    [Fact]
    public void Trabalho_na_folga_e_hora_extra_comum()
    {
        var d = UmDia(new DateOnly(2026, 11, 14), TipoDia.Folga, ["08:00", "12:00"]);
        Assert.Equal((240, 0), (d.HeUtil, d.HeDescanso));
    }

    [Fact]
    public void Folga_sem_trabalho_e_descanso()
    {
        var d = UmDia(new DateOnly(2026, 11, 14), TipoDia.Folga, []);
        Assert.Equal(SituacaoDia.Descanso, d.Situacao);
        Assert.Equal(0, d.MinutosPrevistos);
    }

    [Fact]
    public void Dia_util_sem_marcacao_e_falta()
    {
        var d = UmDia(Segunda, TipoDia.Util, []);
        Assert.Equal(SituacaoDia.Falta, d.Situacao);
        Assert.Equal((528, -528, 0), (d.Falta, d.Saldo, d.Atraso));
    }

    [Fact]
    public void Numero_impar_de_marcacoes_e_inconsistencia()
    {
        var d = UmDia(Segunda, TipoDia.Util, ["08:00", "12:00", "13:00"]);
        Assert.Equal(SituacaoDia.Inconsistente, d.Situacao);
        Assert.Contains(d.Ocorrencias, o => o is { Codigo: "marcacao_impar", Inconsistencia: true });
        Assert.Equal(240, d.MinutosTrabalhados);
        Assert.Equal((0, 0), (d.Atraso, d.Saldo)); // pendente de ajuste, sem débito
    }

    [Fact]
    public void Intervalo_um_pouco_curto_dentro_da_tolerancia_nao_gera_alerta()
    {
        var d = UmDia(Segunda, TipoDia.Util, ["07:58", "12:01", "12:58", "17:48"]);
        Assert.True(d.ToleranciaAplicada);
        Assert.Equal(0, d.IntervaloSuprimido);
        Assert.DoesNotContain(d.Ocorrencias, o => o.Codigo == "intervalo_insuficiente");
    }

    [Fact]
    public void Hoje_com_marcacao_aberta_fica_em_andamento_sem_debito()
    {
        var d = UmDia(Hoje, TipoDia.Util, ["08:00"]);
        Assert.Equal(SituacaoDia.EmAndamento, d.Situacao);
        Assert.Equal((0, 0), (d.Atraso, d.Saldo));
        Assert.DoesNotContain(d.Ocorrencias, o => o.Inconsistencia);
    }

    [Fact]
    public void Dia_futuro_fica_fora_do_periodo()
    {
        var d = UmDia(Hoje.AddDays(3), TipoDia.Util, []);
        Assert.Equal(SituacaoDia.ForaDoPeriodo, d.Situacao);
    }

    [Fact]
    public void Turno_noturno_que_vira_a_meia_noite()
    {
        var turno = new HorarioPrevisto(new(22, 0), null, null, new(2, 0));
        var r = MotorApuracao.Apurar(new EntradaApuracao(Regras with { HoraExtraAposHorario = false },
            [new DiaPrevisto(Segunda, TipoDia.Util, turno), new DiaPrevisto(Segunda.AddDays(1), TipoDia.Util, turno)],
            [new(H(Segunda, "22:00")), new(H(Segunda.AddDays(1), "02:00"))], Hoje));

        var seg = r.Dias[0];
        Assert.Equal(2, seg.Marcacoes.Count);            // a saída das 02:00 pertence à segunda
        Assert.Equal((240, 240, 274), (seg.MinutosTrabalhados, seg.Noturno, seg.NoturnoFicto));
        Assert.Equal(SituacaoDia.Falta, r.Dias[1].Situacao);
    }

    [Theory]
    [InlineData(420, 480)]   // 7h noturnas = 8h fictas
    [InlineData(60, 69)]     // 60 × 60 / 52,5 = 68,57
    [InlineData(0, 0)]
    public void Hora_ficta(int noturno, int ficto) => Assert.Equal(ficto, MotorApuracao.Ficta(noturno));

    [Fact]
    public void Saida_apos_as_22_gera_adicional_noturno()
    {
        var d = UmDia(Segunda, TipoDia.Util, ["13:00", "17:00", "18:00", "23:30"], Regras with { HoraExtraAposHorario = false });
        Assert.Equal(90, d.Noturno);
    }

    [Fact]
    public void Intervalo_de_30_minutos_em_jornada_de_8h()
    {
        var d = UmDia(Segunda, TipoDia.Util, ["08:00", "12:00", "12:30", "17:18"]);
        Assert.Equal((30, 30), (d.Intervalo, d.IntervaloSuprimido));
        Assert.Contains(d.Ocorrencias, o => o.Codigo == "intervalo_insuficiente");
    }

    [Fact]
    public void Jornada_continua_acima_de_6h_sem_intervalo()
    {
        var d = UmDia(Segunda, TipoDia.Util, ["08:00", "15:00"]);
        Assert.Equal((null, 60), (d.Intervalo, d.IntervaloSuprimido));
        Assert.Contains(d.Ocorrencias, o => o.Codigo == "sem_intervalo");
    }

    [Fact]
    public void Jornada_de_5h_exige_15_minutos()
    {
        var d = UmDia(new DateOnly(2026, 11, 14), TipoDia.Folga, ["08:00", "13:00"]);
        Assert.Equal(15, d.IntervaloSuprimido);
    }

    [Fact]
    public void Interjornada_menor_que_11h()
    {
        var d = UmDia(Segunda, TipoDia.Util, ["08:00", "12:00", "13:00", "17:48"], ultimaSaida: H(Segunda.AddDays(-1), "23:00"));
        Assert.Contains(d.Ocorrencias, o => o.Codigo == "interjornada");
    }

    [Fact]
    public void Interjornada_entre_dias_do_periodo()
    {
        var ter = Segunda.AddDays(1);
        var r = MotorApuracao.Apurar(new EntradaApuracao(Regras,
            [new DiaPrevisto(Segunda, TipoDia.Util, Comercial), new DiaPrevisto(ter, TipoDia.Util, Comercial)],
            [new(H(Segunda, "08:00")), new(H(Segunda, "12:00")), new(H(Segunda, "13:00")), new(H(Segunda, "23:00")),
             new(H(ter, "08:00")), new(H(ter, "12:00")), new(H(ter, "13:00")), new(H(ter, "17:48"))], Hoje));
        Assert.DoesNotContain(r.Dias[0].Ocorrencias, o => o.Codigo == "interjornada");
        Assert.Contains(r.Dias[1].Ocorrencias, o => o.Codigo == "interjornada");
    }

    [Fact]
    public void Marcacao_fora_da_cerca_vira_alerta()
    {
        var r = MotorApuracao.Apurar(new EntradaApuracao(Regras, [new DiaPrevisto(Segunda, TipoDia.Util, Comercial)],
            [new(H(Segunda, "08:00"), 1, true, 2300), new(H(Segunda, "12:00"), 2, false), new(H(Segunda, "13:00")), new(H(Segunda, "17:48"))], Hoje));
        var o = Assert.Single(r.Dias[0].Ocorrencias, o => o.Codigo == "fora_cerca");
        Assert.Contains("2,3 km", o.Descricao);
        Assert.Equal(1, r.Totais.AlertasCerca);
        Assert.Equal(SituacaoDia.Normal, r.Dias[0].Situacao);
    }

    [Fact]
    public void Segundos_sao_descartados()
    {
        var r = MotorApuracao.Apurar(new EntradaApuracao(Regras, [new DiaPrevisto(Segunda, TipoDia.Util, Comercial)],
            [new(H(Segunda, "08:00").AddSeconds(59)), new(H(Segunda, "12:00")), new(H(Segunda, "13:00")), new(H(Segunda, "17:48").AddSeconds(30))], Hoje));
        Assert.Equal(new TimeOnly(8, 0), TimeOnly.FromDateTime(r.Dias[0].Marcacoes[0].Local));
        Assert.True(r.Dias[0].ToleranciaAplicada);
    }

    [Fact]
    public void Semana_inteira_com_falta_perde_o_DSR_e_totaliza()
    {
        // seg 9 a dom 15/11: seg exata, ter HE, qua falta, qui atraso 20, sex exata, sáb folga, dom DSR.
        var dias = Enumerable.Range(0, 7).Select(i => Segunda.AddDays(i)).Select(d => d.DayOfWeek switch
        {
            DayOfWeek.Saturday => new DiaPrevisto(d, TipoDia.Folga),
            DayOfWeek.Sunday => new DiaPrevisto(d, TipoDia.Dsr),
            _ => new DiaPrevisto(d, TipoDia.Util, Comercial),
        }).ToList();
        MarcacaoApurada[] Dia(int i, params string[] h) => h.Select(x => new MarcacaoApurada(H(Segunda.AddDays(i), x))).ToArray();
        var marcacoes = Dia(0, "08:00", "12:00", "13:00", "17:48")
            .Concat(Dia(1, "08:00", "12:00", "13:00", "19:00"))
            .Concat(Dia(3, "08:20", "12:00", "13:00", "17:48"))
            .Concat(Dia(4, "08:00", "12:00", "13:00", "17:48")).ToList();

        var r = MotorApuracao.Apurar(new EntradaApuracao(Regras, dias, marcacoes, Hoje));
        var t = r.Totais;

        Assert.Equal(528 * 5, t.MinutosPrevistos);
        Assert.Equal(60, t.HeUtil);
        Assert.Equal(20, t.Atrasos);
        Assert.Equal((1, 528), (t.FaltasDias, t.FaltasMinutos));
        Assert.Equal(12 - 20 - 528, t.Saldo);
        Assert.Equal(1, t.DsrPerdidos);
        Assert.Equal(4, t.DiasTrabalhados);
        Assert.Contains(r.Dias[6].Ocorrencias, o => o.Codigo == "dsr_perdido");
    }

    // ---------- Ajustes (bloco 5) ----------

    [Fact]
    public void Marcacao_incluida_por_ajuste_fecha_o_dia_impar()
    {
        var r = MotorApuracao.Apurar(new EntradaApuracao(Regras, [new DiaPrevisto(Segunda, TipoDia.Util, Comercial)],
            [new(H(Segunda, "08:00"), 1), new(H(Segunda, "12:00"), 2), new(H(Segunda, "17:48"), 3),
             new(H(Segunda, "13:00"), 0, Origem: OrigemMarcacao.Incluida, AguardandoHomologacao: true)], Hoje));
        var d = r.Dias.Single();
        Assert.Equal(SituacaoDia.Normal, d.Situacao);
        Assert.Equal(528, d.MinutosTrabalhados);
        Assert.Equal(OrigemMarcacao.Incluida, d.Marcacoes[2].Origem); // ordenada pela hora
    }

    [Fact]
    public void Marcacao_desconsiderada_aparece_mas_nao_conta()
    {
        var r = MotorApuracao.Apurar(new EntradaApuracao(Regras, [new DiaPrevisto(Segunda, TipoDia.Util, Comercial)],
            [new(H(Segunda, "08:00"), 1), new(H(Segunda, "08:01"), 2, Origem: OrigemMarcacao.Desconsiderada),
             new(H(Segunda, "12:00"), 3), new(H(Segunda, "13:00"), 4), new(H(Segunda, "17:48"), 5)], Hoje));
        var d = r.Dias.Single();
        Assert.Equal(5, d.Marcacoes.Count);
        Assert.Equal((SituacaoDia.Normal, 528), (d.Situacao, d.MinutosTrabalhados));
    }

    [Fact]
    public void Abono_do_dia_inteiro_zera_a_falta_e_mantem_o_DSR()
    {
        var dias = new List<DiaPrevisto>
        {
            new(Segunda, TipoDia.Util, Comercial, AbonoDiaInteiro: true),
            new(Segunda.AddDays(6), TipoDia.Dsr),
        };
        var r = MotorApuracao.Apurar(new EntradaApuracao(Regras, dias, [], Hoje));
        var d = r.Dias[0];
        Assert.Equal(SituacaoDia.Abonado, d.Situacao);
        Assert.Equal((0, 0, 528), (d.Falta, d.Saldo, d.Abonado));
        Assert.Equal((0, 0, 528), (r.Totais.FaltasDias, r.Totais.DsrPerdidos, r.Totais.Abonos));
        Assert.DoesNotContain(r.Dias[1].Ocorrencias, o => o.Codigo == "dsr_perdido");
    }

    [Fact]
    public void Abono_parcial_em_dia_de_falta_reduz_a_falta_e_o_DSR_continua_perdido()
    {
        var r = MotorApuracao.Apurar(new EntradaApuracao(Regras,
            [new(Segunda, TipoDia.Util, Comercial, AbonoMinutos: 240), new(Segunda.AddDays(6), TipoDia.Dsr)], [], Hoje));
        var d = r.Dias[0];
        Assert.Equal(SituacaoDia.Falta, d.Situacao);
        Assert.Equal((288, -288, 240), (d.Falta, d.Saldo, d.Abonado));
        Assert.Equal(1, r.Totais.DsrPerdidos);
    }

    [Fact]
    public void Abono_cobre_atraso_mas_nao_vira_credito()
    {
        var dia = new DiaPrevisto(Segunda, TipoDia.Util, Comercial, AbonoMinutos: 120);
        var r = MotorApuracao.Apurar(new EntradaApuracao(Regras, [dia],
            [new(H(Segunda, "09:30")), new(H(Segunda, "12:00")), new(H(Segunda, "13:00")), new(H(Segunda, "17:48"))], Hoje));
        var d = r.Dias.Single();
        Assert.Equal((0, 0, 90), (d.Atraso, d.Saldo, d.Abonado)); // atraso de 1h30, abono de 2h: usa 1h30
    }
}
