using FskJornada.Domain.Comum;
using FskJornada.Domain.Ponto;

namespace FskJornada.Domain.Tests;

public class AjusteTests
{
    private static readonly DateOnly Hoje = new(2026, 12, 1);
    private static readonly DateTimeOffset Agora = new(2026, 12, 1, 15, 0, 0, TimeSpan.Zero);
    private static readonly Ator Operador = new(Guid.NewGuid(), "Operador");
    private static readonly Ator Gestor = new(Guid.NewGuid(), "Coordenador");
    private static readonly MotivoAjuste Esquecimento = new("Esquecimento", TiposAjuste.Incluir, false);
    private static readonly MotivoAjuste Atestado = new("Atestado", TiposAjuste.Abonar, true);

    private static Ajuste Inclusao(MotivoAjuste? motivo = null, bool rh = false) =>
        Ajuste.Criar(Guid.NewGuid(), new DateOnly(2026, 11, 24), TipoAjuste.Incluir, motivo ?? Esquecimento,
            "Esqueci de marcar o retorno do almoço", rh ? Gestor : Operador, Agora, Hoje, rh,
            dataHoraProposta: new DateTime(2026, 11, 24, 13, 0, 30));

    [Fact]
    public void Fluxo_completo_grava_um_evento_por_transicao()
    {
        var a = Inclusao();
        Assert.Equal(StatusAjuste.PendenteGestor, a.Status);
        Assert.Equal(new DateTime(2026, 11, 24, 13, 0, 0), a.DataHoraProposta); // segundos descartados

        a.Aprovar(Gestor, "ok", Agora, homologarJunto: false, motivoExigeAnexo: false);
        Assert.True(a.Vigente);
        Assert.True(a.Aberto);
        a.Homologar(new Ator(Guid.NewGuid(), "RH"), null, Agora);

        Assert.Equal(StatusAjuste.Homologado, a.Status);
        Assert.Equal([AcaoAjuste.Solicitar, AcaoAjuste.Aprovar, AcaoAjuste.Homologar], a.Eventos.Select(e => e.Acao));
        Assert.Equal(StatusAjuste.Aprovado, a.Eventos[2].DeStatus);
    }

    [Fact]
    public void RH_lancando_nasce_homologado()
    {
        var a = Inclusao(rh: true);
        Assert.Equal(StatusAjuste.Homologado, a.Status);
        Assert.Equal(AcaoAjuste.LancarRh, Assert.Single(a.Eventos).Acao);
    }

    [Fact]
    public void Aprovar_com_homologacao_junto_vai_direto_para_homologado()
    {
        var a = Inclusao();
        a.Aprovar(Gestor, null, Agora, homologarJunto: true, motivoExigeAnexo: false);
        Assert.Equal(StatusAjuste.Homologado, a.Status);
        Assert.Equal(3, a.Eventos.Count);
    }

    [Fact]
    public void Rejeitar_exige_comentario_e_e_final()
    {
        var a = Inclusao();
        Assert.Equal("comentario_obrigatorio", Assert.Throws<DomainException>(() => a.Rejeitar(Gestor, " ", Agora)).Codigo);
        a.Rejeitar(Gestor, "Você estava de folga", Agora);
        Assert.Equal("ajuste_status_invalido",
            Assert.Throws<DomainException>(() => a.Aprovar(Gestor, null, Agora, false, false)).Codigo);
    }

    [Fact]
    public void So_o_autor_cancela_e_so_enquanto_pendente()
    {
        var a = Inclusao();
        Assert.Equal("ajuste_nao_e_autor", Assert.Throws<DomainException>(() => a.Cancelar(Gestor, Agora)).Codigo);
        a.Cancelar(Operador, Agora);
        Assert.Equal(StatusAjuste.Cancelado, a.Status);
        Assert.False(a.Aberto);
    }

    [Fact]
    public void Motivo_que_exige_anexo_bloqueia_a_aprovacao_sem_anexo()
    {
        var a = Ajuste.Criar(Guid.NewGuid(), new DateOnly(2026, 11, 24), TipoAjuste.Abonar, Atestado, "Consulta médica",
            Operador, Agora, Hoje, false);
        Assert.Null(a.AbonoMinutos); // dia inteiro
        Assert.Equal("ajuste_sem_anexo", Assert.Throws<DomainException>(() => a.Aprovar(Gestor, null, Agora, false, true)).Codigo);
        a.Anexar(Operador, "atestado.pdf", "application/pdf", 1000, "x/atestado.pdf", new string('a', 64), Agora, false);
        a.Aprovar(Gestor, null, Agora, false, true);
        Assert.Equal(StatusAjuste.Aprovado, a.Status);
    }

    [Theory]
    [InlineData(TipoAjuste.Abonar, "motivo_incompativel")]
    public void Motivo_precisa_aceitar_o_tipo(TipoAjuste tipo, string codigo) =>
        Assert.Equal(codigo, Assert.Throws<DomainException>(() =>
            Ajuste.Criar(Guid.NewGuid(), Hoje, tipo, Esquecimento, "Justificativa", Operador, Agora, Hoje, false)).Codigo);

    [Fact]
    public void Validacoes_de_criacao()
    {
        var outros = new MotivoAjuste("Outros", TiposAjuste.Todos, false);
        DomainException Erro(Action a) => Assert.Throws<DomainException>(a);
        Assert.Equal("ajuste_futuro", Erro(() => Ajuste.Criar(Guid.NewGuid(), Hoje.AddDays(1), TipoAjuste.Abonar, outros, "Justificativa", Operador, Agora, Hoje, false)).Codigo);
        Assert.Equal("justificativa_curta", Erro(() => Ajuste.Criar(Guid.NewGuid(), Hoje, TipoAjuste.Abonar, outros, "oi", Operador, Agora, Hoje, false)).Codigo);
        Assert.Equal("ajuste_sem_hora", Erro(() => Ajuste.Criar(Guid.NewGuid(), Hoje, TipoAjuste.Incluir, outros, "Justificativa", Operador, Agora, Hoje, false)).Codigo);
        Assert.Equal("ajuste_hora_fora_do_dia", Erro(() => Ajuste.Criar(Guid.NewGuid(), Hoje, TipoAjuste.Incluir, outros, "Justificativa", Operador, Agora, Hoje, false,
            dataHoraProposta: new DateTime(2026, 11, 29, 8, 0, 0))).Codigo);
        Assert.Equal("ajuste_sem_marcacao", Erro(() => Ajuste.Criar(Guid.NewGuid(), Hoje, TipoAjuste.Desconsiderar, outros, "Justificativa", Operador, Agora, Hoje, false)).Codigo);
        Assert.Equal("abono_incompleto", Erro(() => Ajuste.Criar(Guid.NewGuid(), Hoje, TipoAjuste.Abonar, outros, "Justificativa", Operador, Agora, Hoje, false,
            abonoInicio: new TimeOnly(8, 0))).Codigo);
        Assert.Equal("abono_invalido", Erro(() => Ajuste.Criar(Guid.NewGuid(), Hoje, TipoAjuste.Abonar, outros, "Justificativa", Operador, Agora, Hoje, false,
            abonoInicio: new TimeOnly(10, 0), abonoFim: new TimeOnly(9, 0))).Codigo);

        var parcial = Ajuste.Criar(Guid.NewGuid(), Hoje, TipoAjuste.Abonar, outros, "Consulta", Operador, Agora, Hoje, false,
            abonoInicio: new TimeOnly(8, 0), abonoFim: new TimeOnly(10, 30));
        Assert.Equal(150, parcial.AbonoMinutos);
    }

    [Theory]
    [InlineData(1, "2026-11-01", "2026-11-01", "2026-11-30")]
    [InlineData(21, "2026-11-01", "2026-10-21", "2026-11-20")]
    [InlineData(21, "2026-01-01", "2025-12-21", "2026-01-20")]
    [InlineData(16, "2026-03-01", "2026-02-16", "2026-03-15")]
    public void Intervalo_da_competencia(int diaInicio, string competencia, string inicio, string fim)
    {
        var (i, f) = PeriodoApuracao.Intervalo(DateOnly.Parse(competencia), diaInicio);
        Assert.Equal((DateOnly.Parse(inicio), DateOnly.Parse(fim)), (i, f));
    }

    [Theory]
    [InlineData(1, "2026-11-30", "2026-11-01")]
    [InlineData(21, "2026-11-20", "2026-11-01")]
    [InlineData(21, "2026-11-21", "2026-12-01")]
    [InlineData(21, "2026-12-25", "2027-01-01")]
    public void Competencia_de_uma_data(int diaInicio, string data, string competencia) =>
        Assert.Equal(DateOnly.Parse(competencia), PeriodoApuracao.CompetenciaDe(DateOnly.Parse(data), diaInicio));

    [Fact]
    public void Periodo_fecha_so_depois_do_fim_e_reabre_com_motivo()
    {
        var p = new PeriodoApuracao(new DateOnly(2026, 11, 1), new DateOnly(2026, 11, 1), new DateOnly(2026, 11, 30));
        Assert.Equal("periodo_em_curso", Assert.Throws<DomainException>(() => p.Fechar(Guid.NewGuid(), Agora, new DateOnly(2026, 11, 30), "h")).Codigo);
        p.IniciarFechamento();
        Assert.False(p.AceitaSolicitacao);
        Assert.True(p.AceitaDecisao);
        p.Fechar(Guid.NewGuid(), Agora, Hoje, new string('f', 64));
        Assert.Equal((StatusPeriodo.Fechado, 1), (p.Status, p.NumeroFechamento));
        Assert.False(p.AceitaDecisao);
        Assert.Throws<DomainException>(() => p.Reabrir(Guid.NewGuid(), "", Agora));
        p.Reabrir(Guid.NewGuid(), "Atestado entregue depois", Agora);
        p.Fechar(Guid.NewGuid(), Agora, Hoje, new string('e', 64));
        Assert.Equal(2, p.NumeroFechamento);
    }
}
