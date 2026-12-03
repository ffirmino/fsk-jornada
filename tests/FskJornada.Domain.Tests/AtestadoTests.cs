using FskJornada.Domain.Comum;
using FskJornada.Domain.Ponto;

namespace FskJornada.Domain.Tests;

public class AtestadoTests
{
    private static readonly DateOnly Hoje = new(2026, 12, 10);
    private static readonly DateTimeOffset Agora = new(2026, 12, 10, 15, 0, 0, TimeSpan.Zero);

    private static Atestado Afastamento(DateOnly ini, DateOnly fim, string? crm = null) =>
        Atestado.Criar(Guid.NewGuid(), Guid.NewGuid(), TipoAtestado.Afastamento, ini, fim, null, null, "Dra. Ana", crm, null,
            "atestado.pdf", "application/pdf", 1000, "x/a.pdf", "abc", Agora, Hoje);

    private static Atestado Comparecimento(DateOnly dia, TimeOnly ini, TimeOnly fim) =>
        Atestado.Criar(Guid.NewGuid(), Guid.NewGuid(), TipoAtestado.Comparecimento, dia, dia, ini, fim, null, null, null,
            "decl.jpg", "image/jpeg", 1000, "x/d.jpg", "def", Agora, Hoje);

    private static ExtracaoAtestado Lido(string? paciente = "Otávio Operador", DateOnly? emissao = null, int? dias = 3,
        DateOnly? ini = null, DateOnly? fim = null, string? crm = "123456", bool? assinatura = true, bool legivel = true,
        IReadOnlyList<string>? adulteracao = null, TimeOnly? hi = null, TimeOnly? hf = null) =>
        new(legivel, true, paciente, emissao ?? new DateOnly(2026, 12, 8), ini, fim, dias, hi, hf, "Dra. Ana Souza", crm, "SP",
            assinatura, true, adulteracao ?? [], null);

    [Fact]
    public void Afastamento_valido_tem_dias_e_nasce_pendente()
    {
        var a = Afastamento(new(2026, 12, 8), new(2026, 12, 10));
        Assert.Equal(3, a.Dias);
        Assert.Equal(StatusAtestado.Pendente, a.Status);
        Assert.Equal(ResultadoIa.NaoAvaliado, a.ResultadoIa);
    }

    [Theory]
    [InlineData("2026-12-10", "2026-12-08", "atestado_periodo")]
    [InlineData("2026-01-01", "2026-01-02", "atestado_antigo")]
    [InlineData("2027-02-01", "2027-02-02", "atestado_futuro")]
    [InlineData("2026-12-01", "2027-05-01", "atestado_longo")]
    public void Periodo_invalido_e_recusado(string ini, string fim, string codigo) =>
        Assert.Equal(codigo, Assert.Throws<DomainException>(() => Afastamento(DateOnly.Parse(ini), DateOnly.Parse(fim))).Codigo);

    [Fact]
    public void Comparecimento_exige_horario_num_dia_so()
    {
        var c = Comparecimento(new(2026, 12, 9), new(9, 0), new(11, 30));
        Assert.Equal(150, c.MinutosComparecimento);
        Assert.Equal("atestado_horario", Assert.Throws<DomainException>(() => Comparecimento(new(2026, 12, 9), new(11, 0), new(9, 0))).Codigo);
    }

    [Fact]
    public void So_quem_enviou_cancela_e_so_pendente_e_decidido()
    {
        var a = Afastamento(new(2026, 12, 8), new(2026, 12, 9));
        Assert.Equal("atestado_nao_e_autor", Assert.Throws<DomainException>(() => a.Cancelar(Guid.NewGuid())).Codigo);
        a.Recusar(Guid.NewGuid(), "Documento sem assinatura", Agora);
        Assert.Equal(StatusAtestado.Recusado, a.Status);
        Assert.Equal("atestado_status_invalido", Assert.Throws<DomainException>(() => a.Aceitar(Guid.NewGuid(), null, Agora)).Codigo);
    }

    // ---------- Análise ----------

    [Fact]
    public void Documento_que_bate_com_o_pedido_e_consistente()
    {
        var r = AnaliseAtestado.Comparar(Afastamento(new(2026, 12, 8), new(2026, 12, 10)), "Otávio Operador", Lido(), Hoje);
        Assert.Equal(ResultadoIa.Consistente, r.Resultado);
        Assert.Empty(r.Alertas);
    }

    [Fact]
    public void Pedido_com_mais_dias_que_o_documento_e_divergente()
    {
        var r = AnaliseAtestado.Comparar(Afastamento(new(2026, 12, 8), new(2026, 12, 12)), "Otávio Operador", Lido(dias: 2), Hoje);
        Assert.Equal(ResultadoIa.Divergente, r.Resultado);
        Assert.Contains(r.Alertas, a => a.Codigo == "dias_a_mais" && a.Grave);
        Assert.Contains(r.Alertas, a => a.Codigo == "periodo_fora");
    }

    [Theory]
    [InlineData("OTAVIO OPERADOR", true)]
    [InlineData("Otávio dos Santos Operador", true)]
    [InlineData("Otavio", true)]
    [InlineData("Otávio Silva", false)]
    [InlineData("Maria Operador", false)]
    public void Nome_do_paciente_tolera_acento_caixa_e_nome_do_meio(string doc, bool mesmo) =>
        Assert.Equal(mesmo, AnaliseAtestado.MesmoNome("Otávio Operador", doc));

    [Fact]
    public void Paciente_diferente_crm_diferente_e_adulteracao_sao_graves()
    {
        var r = AnaliseAtestado.Comparar(Afastamento(new(2026, 12, 8), new(2026, 12, 10), crm: "CRM-SP 99999"), "Otávio Operador",
            Lido(paciente: "Carlos Pereira", adulteracao: ["data com rasura sobre o número de dias"]), Hoje);
        Assert.Equal(ResultadoIa.Divergente, r.Resultado);
        Assert.Equal(["paciente_diferente", "crm_diferente", "adulteracao"], r.Alertas.Where(a => a.Grave).Select(a => a.Codigo));
    }

    [Fact]
    public void Faltas_menores_sao_observacoes_sem_reprovar()
    {
        var r = AnaliseAtestado.Comparar(Afastamento(new(2026, 12, 8), new(2026, 12, 10)), "Otávio Operador",
            Lido(crm: null, assinatura: false), Hoje);
        Assert.Equal(ResultadoIa.Consistente, r.Resultado);
        Assert.Equal(["sem_crm", "sem_assinatura"], r.Alertas.Select(a => a.Codigo));
        Assert.All(r.Alertas, a => Assert.False(a.Grave));
    }

    [Fact]
    public void Ilegivel_para_na_hora()
    {
        var r = AnaliseAtestado.Comparar(Afastamento(new(2026, 12, 8), new(2026, 12, 10)), "Otávio Operador", Lido(legivel: false), Hoje);
        Assert.Equal(ResultadoIa.Ilegivel, r.Resultado);
        Assert.Single(r.Alertas);
    }

    [Fact]
    public void Comparecimento_confere_data_e_horario_com_15_minutos_de_folga()
    {
        var pedido = Comparecimento(new(2026, 12, 9), new(9, 0), new(11, 30));
        var ok = AnaliseAtestado.Comparar(pedido, "Otávio Operador",
            Lido(emissao: new(2026, 12, 9), dias: null, hi: new(9, 10), hf: new(11, 20)), Hoje);
        Assert.Equal(ResultadoIa.Consistente, ok.Resultado);

        var fora = AnaliseAtestado.Comparar(pedido, "Otávio Operador",
            Lido(emissao: new(2026, 12, 9), dias: null, hi: new(10, 0), hf: new(11, 0)), Hoje);
        Assert.Contains(fora.Alertas, a => a.Codigo == "horario_fora" && a.Grave);
    }

    // ---------- Aceite do espelho ----------

    [Fact]
    public void Aceite_e_final_e_contestacao_exige_motivo()
    {
        Assert.Throws<DomainException>(() => new AceiteEspelho(Guid.NewGuid(), 1, Guid.NewGuid(), Guid.NewGuid(), "h", SituacaoAceite.Contestado,
            " ", null, "Portal", Agora));

        var c = new AceiteEspelho(Guid.NewGuid(), 1, Guid.NewGuid(), Guid.NewGuid(), "h", SituacaoAceite.Contestado,
            "Falta a hora extra do dia 5", "10.0.0.1", "Portal", Agora);
        c.Responder(SituacaoAceite.Aceito, null, Agora.AddHours(2));
        Assert.Equal(SituacaoAceite.Aceito, c.Situacao);
        Assert.Null(c.Motivo);
        Assert.Equal("aceite_ja_dado", Assert.Throws<DomainException>(() => c.Responder(SituacaoAceite.Contestado, "x", Agora)).Codigo);
    }
}

public sealed class SelfieTests
{
    [Fact]
    public void Selfie_aceita_jpeg_e_png_ate_400_kb()
    {
        SelfieMarcacao.Validar([0xFF, 0xD8, 0xFF, 0xE0, 1]);
        SelfieMarcacao.Validar([0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A, 0]);
        Assert.Equal("selfie_formato", Assert.Throws<FskJornada.Domain.Comum.DomainException>(() => SelfieMarcacao.Validar("%PDF-1.4"u8.ToArray())).Codigo);
        var grande = new byte[SelfieMarcacao.TamanhoMaximo + 1];
        grande[0] = 0xFF; grande[1] = 0xD8; grande[2] = 0xFF;
        Assert.Equal("selfie_tamanho", Assert.Throws<FskJornada.Domain.Comum.DomainException>(() => SelfieMarcacao.Validar(grande)).Codigo);
    }

    [Fact]
    public void Retencao_da_selfie_vai_de_30_dias_a_5_anos()
    {
        var t = new FskJornada.Domain.Core.Tenant("Empresa Teste", "11222333000181");
        t.ConfigurarSelfie(FskJornada.Domain.Core.ModoSelfie.Obrigatoria, 30);
        Assert.Equal(FskJornada.Domain.Core.ModoSelfie.Obrigatoria, t.SelfieModo);
        Assert.Throws<FskJornada.Domain.Comum.DomainException>(() => t.ConfigurarSelfie(FskJornada.Domain.Core.ModoSelfie.Opcional, 29));
        Assert.Throws<FskJornada.Domain.Comum.DomainException>(() => t.ConfigurarSelfie(FskJornada.Domain.Core.ModoSelfie.Opcional, 1826));
    }
}
