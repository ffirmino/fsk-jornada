using FskJornada.Domain.Comum;
using FskJornada.Domain.Ponto;

namespace FskJornada.Domain.Tests;

public class JornadaTests
{
    private static readonly ParametrosJornada Padrao = new(HoraExtraApos: new TimeOnly(18, 0));

    private static List<JornadaDia> Semana(Func<DayOfWeek, JornadaDia> util, bool sabadoUtil = false) =>
    [
        util(DayOfWeek.Monday), util(DayOfWeek.Tuesday), util(DayOfWeek.Wednesday), util(DayOfWeek.Thursday), util(DayOfWeek.Friday),
        sabadoUtil ? util(DayOfWeek.Saturday) : JornadaDia.Folga(DayOfWeek.Saturday),
        JornadaDia.Folga(DayOfWeek.Sunday, dsr: true),
    ];

    private static string Codigo(Action a) => Assert.Throws<DomainException>(a).Codigo;

    [Fact]
    public void Comercial_soma_44_horas_com_8h48_por_dia()
    {
        var j = Jornada.Comercial();
        Assert.Equal(44 * 60, j.CargaSemanalMin);
        Assert.Equal(8 * 60 + 48, j.Dia(DayOfWeek.Monday).MinutosPrevistos);
        Assert.Equal(60, j.Dia(DayOfWeek.Monday).MinutosIntervalo);
        Assert.Equal(DayOfWeek.Monday, j.Dias[0].DiaSemana);
    }

    [Fact]
    public void Mais_de_44_horas_na_semana_e_recusado() =>
        Assert.Equal("jornada_semanal_excedida", Codigo(() => new Jornada("6x8",
            Semana(d => new JornadaDia(d, new(8, 0), new(12, 0), new(13, 0), new(17, 0)), sabadoUtil: true), Padrao)));

    [Fact]
    public void Mais_de_6_horas_sem_1_hora_de_intervalo_e_recusado() =>
        Assert.Equal("intervalo_insuficiente", Codigo(() => new Jornada("sem almoço",
            Semana(d => new JornadaDia(d, new(9, 0), new(12, 0), new(12, 30), new(16, 30))), Padrao)));

    [Fact]
    public void Seis_horas_corridas_sao_aceitas()
    {
        var j = new Jornada("6h", Semana(d => new JornadaDia(d, new(8, 0), null, null, new(14, 0))), Padrao);
        Assert.Equal(30 * 60, j.CargaSemanalMin);
    }

    [Fact]
    public void Turno_noturno_atravessa_a_meia_noite()
    {
        var j = new Jornada("noturno", Semana(d => new JornadaDia(d, new(22, 0), new(2, 0), new(3, 0), new(6, 0))), Padrao);
        Assert.Equal(7 * 60, j.Dia(DayOfWeek.Monday).MinutosPrevistos);
    }

    [Fact]
    public void Horarios_fora_de_ordem_sao_recusados() =>
        Assert.Equal("jornada_ordem", Codigo(() => new Jornada("x",
            Semana(d => new JornadaDia(d, new(8, 0), new(13, 0), new(12, 0), new(17, 0))), Padrao)));

    [Fact]
    public void Precisa_de_um_dsr_e_o_dsr_precisa_ser_folga()
    {
        var semDsr = Semana(d => new JornadaDia(d, new(8, 0), null, null, new(12, 0)));
        semDsr[6] = JornadaDia.Folga(DayOfWeek.Sunday);
        Assert.Equal("dsr_obrigatorio", Codigo(() => new Jornada("x", semDsr, Padrao)));

        var dsrTrabalhado = Semana(d => new JornadaDia(d, new(8, 0), null, null, new(12, 0)));
        dsrTrabalhado[6] = new JornadaDia(DayOfWeek.Sunday, new(8, 0), null, null, new(12, 0), dsr: true);
        Assert.Equal("dsr_invalido", Codigo(() => new Jornada("x", dsrTrabalhado, Padrao)));
    }

    [Theory]
    [InlineData(6, 10, 50, 20, "tolerancia_invalida")]
    [InlineData(5, 11, 50, 20, "tolerancia_invalida")]
    [InlineData(5, 10, 40, 20, "percentual_he_invalido")]
    [InlineData(5, 10, 50, 10, "percentual_noturno_invalido")]
    public void Parametros_abaixo_do_minimo_legal_sao_recusados(int tolMarc, int tolDia, int he, int noturno, string codigo) =>
        Assert.Equal(codigo, Codigo(() => new Jornada("x", Semana(d => new JornadaDia(d, new(8, 0), null, null, new(12, 0))),
            new ParametrosJornada(tolMarc, tolDia, ModoHoraExtra.AposHorario, new TimeOnly(18, 0), he, 100, null, null, noturno))));
}

public class FeriadoTests
{
    [Theory]
    [InlineData(2025, 4, 20)]
    [InlineData(2026, 4, 5)]
    [InlineData(2027, 3, 28)]
    [InlineData(2028, 4, 16)]
    public void Pascoa_calculada_corretamente(int ano, int mes, int dia) =>
        Assert.Equal(new DateOnly(ano, mes, dia), FeriadosNacionais.Pascoa(ano));

    [Fact]
    public void Nacionais_de_2026_incluem_sexta_santa_e_consciencia_negra()
    {
        var f = FeriadosNacionais.Do(2026);
        Assert.Equal(10, f.Count);
        Assert.Contains(f, x => x.Data == new DateOnly(2026, 4, 3) && x.Descricao == "Sexta-feira Santa");
        Assert.Contains(f, x => x.Data == new DateOnly(2026, 11, 20));
        Assert.DoesNotContain(f, x => x.Descricao.Contains("Carnaval"));
    }

    [Fact]
    public void Recorrente_repete_todo_ano_e_29_de_fevereiro_vira_28()
    {
        var aniversario = new Feriado(new DateOnly(2026, 1, 25), "Aniversário de SP", AbrangenciaFeriado.Municipal, true, null);
        Assert.Equal(new DateOnly(2030, 1, 25), aniversario.NoAno(2030));

        var bissexto = new Feriado(new DateOnly(2028, 2, 29), "Data bissexta", AbrangenciaFeriado.Empresa, true, null);
        Assert.Equal(new DateOnly(2027, 2, 28), bissexto.NoAno(2027));

        var unico = new Feriado(new DateOnly(2026, 6, 12), "Jogo do Brasil", AbrangenciaFeriado.Empresa, false, null);
        Assert.Null(unico.NoAno(2027));
    }

    [Fact]
    public void Empresa_nao_cadastra_feriado_nacional() =>
        Assert.Throws<DomainException>(() => new Feriado(new DateOnly(2026, 12, 25), "Natal", AbrangenciaFeriado.Nacional, false, null));
}
