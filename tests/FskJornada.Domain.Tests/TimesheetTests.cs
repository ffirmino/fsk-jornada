using FskJornada.Domain.Comum;
using FskJornada.Domain.Timesheet;

namespace FskJornada.Domain.Tests;

public sealed class TimesheetTests
{
    private static readonly DateOnly Hoje = new(2026, 12, 3);
    private static readonly DateTimeOffset Agora = new(2026, 12, 3, 12, 0, 0, TimeSpan.Zero);

    [Theory]
    [InlineData(0, 0, SituacaoConciliacao.Livre)]
    [InlineData(480, 480, SituacaoConciliacao.Conciliado)]
    [InlineData(480, 470, SituacaoConciliacao.Conciliado)]   // tolerância de 10 min
    [InlineData(480, 490, SituacaoConciliacao.Conciliado)]
    [InlineData(480, 465, SituacaoConciliacao.FaltaLancar)]
    [InlineData(480, 0, SituacaoConciliacao.FaltaLancar)]
    [InlineData(0, 60, SituacaoConciliacao.AcimaDoTrabalhado)]
    [InlineData(480, 495, SituacaoConciliacao.AcimaDoTrabalhado)]
    public void Conciliacao_do_dia(int trabalhado, int lancado, SituacaoConciliacao esperado) =>
        Assert.Equal(esperado, Conciliacao.Do(trabalhado, lancado));

    [Fact]
    public void Lancamento_exige_narrativa_minutos_validos_e_data_passada()
    {
        LancamentoHoras L(int min, string narr, DateOnly data) =>
            new(Guid.NewGuid(), Guid.NewGuid(), data, min, narr, true, Guid.NewGuid(), Agora, Hoje);
        var ok = L(90, "  Revisão do contrato com o cliente  ", Hoje);
        Assert.Equal("Revisão do contrato com o cliente", ok.Narrativa);
        Assert.Null(ok.AlteradoEm);
        Assert.Equal("narrativa_curta", Assert.Throws<DomainException>(() => L(90, "reunião", Hoje)).Codigo);
        Assert.Equal("minutos_invalidos", Assert.Throws<DomainException>(() => L(0, "Revisão do contrato", Hoje)).Codigo);
        Assert.Equal("minutos_invalidos", Assert.Throws<DomainException>(() => L(1441, "Revisão do contrato", Hoje)).Codigo);
        Assert.Equal("data_futura", Assert.Throws<DomainException>(() => L(60, "Revisão do contrato", Hoje.AddDays(1))).Codigo);

        ok.Alterar(ok.ProjetoId, Hoje, 120, "Revisão do contrato e ajustes", false, Agora.AddMinutes(5), Hoje);
        Assert.Equal(Agora.AddMinutes(5), ok.AlteradoEm);
        Assert.False(ok.Faturavel);
    }

    [Fact]
    public void Cliente_guarda_o_documento_so_com_digitos()
    {
        var c = new Cliente(" ACME Ltda ", "11.222.333/0001-81");
        Assert.Equal("ACME Ltda", c.Nome);
        Assert.Equal("11222333000181", c.Documento);
        Assert.Equal("codigo_invalido", Assert.Throws<DomainException>(() => new Projeto(c.Id, "Projeto", new string('x', 31), true)).Codigo);
    }
}
