using FskJornada.Domain.Comum;
using FskJornada.Domain.Ponto;

namespace FskJornada.Domain.Tests;

public sealed class BancoHorasTests
{
    private static readonly Guid Colab = Guid.NewGuid();
    private static readonly DateTimeOffset Agora = new(2026, 12, 3, 12, 0, 0, TimeSpan.Zero);

    private static MovimentoBanco Mes(int ano, int mes, int saldo, int prazo = 6) =>
        MovimentoBanco.Apuracao(Colab, Guid.NewGuid(), new DateOnly(ano, mes, DateTime.DaysInMonth(ano, mes)), $"{ano}-{mes:00}", saldo, prazo, Agora);

    [Fact]
    public void Debitos_consomem_os_creditos_mais_antigos_primeiro()
    {
        var jan = Mes(2026, 1, 600);  // 10h, vence 31/07
        var fev = Mes(2026, 2, 300);  // 5h, vence 28/08
        var mar = Mes(2026, 3, -420); // folgou 7h
        var s = ExtratoBanco.Calcular([jan, fev, mar], new DateOnly(2026, 4, 10));
        Assert.Equal(480, s.Saldo);
        Assert.Equal([180, 300], s.Creditos.Select(c => c.Restante));
        Assert.Equal(new DateOnly(2026, 7, 31), s.Creditos[0].Vencimento);
        Assert.Empty(s.Vencidos);
    }

    [Fact]
    public void Credito_que_passou_do_prazo_fica_vencido_ate_a_rotina_baixar()
    {
        var jan = Mes(2026, 1, 600);
        var fev = Mes(2026, 2, -120);
        var hoje = new DateOnly(2026, 8, 1);
        var s = ExtratoBanco.Calcular([jan, fev], hoje);
        var vencido = Assert.Single(s.Vencidos);
        Assert.Equal(480, vencido.Restante);

        var baixa = MovimentoBanco.Vencido(Colab, vencido.Vencimento!.Value, vencido.Restante, "2026-01", Agora);
        Assert.Equal("2026-07", baixa.CompetenciaFolha);
        var depois = ExtratoBanco.Calcular([jan, fev, baixa], hoje);
        Assert.Equal(0, depois.Saldo);
        Assert.Empty(depois.Vencidos);
    }

    [Fact]
    public void Saldo_negativo_e_quitado_pelo_proximo_credito()
    {
        var jan = Mes(2026, 1, -300);
        var fev = Mes(2026, 2, 500);
        var s = ExtratoBanco.Calcular([jan, fev], new DateOnly(2026, 3, 5));
        Assert.Equal(200, s.Saldo);
        Assert.Equal(200, Assert.Single(s.Creditos).Restante);
        Assert.Equal(-300, ExtratoBanco.Calcular([jan], new DateOnly(2026, 2, 5)).Saldo);
    }

    [Fact]
    public void Pagamento_e_desconto_mexem_no_saldo_com_o_sinal_certo()
    {
        var jan = Mes(2026, 1, 600);
        var pago = MovimentoBanco.Manual(Colab, TipoMovimentoBanco.Pagamento, new DateOnly(2026, 2, 5), 240, "Pagamento em folha", "2026-02", Guid.NewGuid(), Agora);
        Assert.Equal(-240, pago.Minutos);
        Assert.Equal(360, ExtratoBanco.Calcular([jan, pago], new DateOnly(2026, 2, 6)).Saldo);
        var neg = Mes(2026, 1, -300);
        var desc = MovimentoBanco.Manual(Colab, TipoMovimentoBanco.Desconto, new DateOnly(2026, 2, 5), 300, "Desconto em folha", "2026-02", Guid.NewGuid(), Agora);
        Assert.Equal(0, ExtratoBanco.Calcular([neg, desc], new DateOnly(2026, 2, 6)).Saldo);
        Assert.Equal("competencia_obrigatoria", Assert.Throws<DomainException>(() =>
            MovimentoBanco.Manual(Colab, TipoMovimentoBanco.Pagamento, new DateOnly(2026, 2, 5), 60, "x pago", null, Guid.NewGuid(), Agora)).Codigo);
        Assert.Throws<DomainException>(() =>
            MovimentoBanco.Manual(Colab, TipoMovimentoBanco.Vencimento, new DateOnly(2026, 2, 5), 60, "manual", "2026-02", Guid.NewGuid(), Agora));
    }

    [Fact]
    public void Refechar_o_periodo_refaz_o_saldo_e_o_vencimento()
    {
        var m = Mes(2026, 1, 120, prazo: 12);
        Assert.Equal(new DateOnly(2027, 1, 31), m.Vencimento);
        m.AtualizarApuracao(-60, new DateOnly(2026, 1, 31), 12, Agora);
        Assert.Equal(-60, m.Minutos);
        Assert.Null(m.Vencimento);
    }

    [Fact]
    public void Prazo_do_banco_vai_de_1_a_12_meses()
    {
        var t = new FskJornada.Domain.Core.Tenant("Empresa Teste", "11222333000181");
        t.ConfigurarBancoHoras(true, 12);
        Assert.True(t.BancoHorasAtivo);
        Assert.Throws<DomainException>(() => t.ConfigurarBancoHoras(true, 13));
        Assert.Throws<DomainException>(() => t.ConfigurarBancoHoras(true, 0));
    }
}
