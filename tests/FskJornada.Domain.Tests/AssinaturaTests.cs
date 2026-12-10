using FskJornada.Domain.Comum;
using FskJornada.Domain.Core;

namespace FskJornada.Domain.Tests;

public class AssinaturaTests
{
    private static readonly DateOnly Hoje = new(2026, 12, 10);
    private static readonly DateTimeOffset Agora = new(2026, 12, 10, 12, 0, 0, TimeSpan.Zero);

    [Fact]
    public void Teste_de_60_dias_conta_o_primeiro_e_o_ultimo_dia_e_bloqueia_depois()
    {
        var a = Assinatura.NovoTeste(Guid.NewGuid(), PlanoAssinatura.Gestao, Hoje);
        Assert.Equal(new DateOnly(2027, 2, 7), a.TesteFim);
        Assert.Equal(60, a.DiasRestantesTeste(Hoje));
        Assert.Equal(1, a.DiasRestantesTeste(a.TesteFim));
        Assert.False(a.Bloqueada(a.TesteFim));
        Assert.True(a.Bloqueada(a.TesteFim.AddDays(1)));
        Assert.True(a.TesteVencido(a.TesteFim.AddDays(1)));
    }

    [Fact]
    public void Estender_soma_ao_fim_ou_a_hoje_se_ja_venceu_e_respeita_o_maximo()
    {
        var a = Assinatura.NovoTeste(Guid.NewGuid(), PlanoAssinatura.Ponto, Hoje, 30);
        a.EstenderTeste(15, Hoje);
        Assert.Equal(Hoje.AddDays(44), a.TesteFim);
        var depois = a.TesteFim.AddDays(10);
        a.EstenderTeste(5, depois);
        Assert.Equal(depois.AddDays(4), a.TesteFim);
        Assert.Equal("teste_longo", Assert.Throws<DomainException>(() => a.EstenderTeste(170, Hoje)).Codigo);
    }

    [Fact]
    public void Ativar_suspender_reativar_e_cancelar()
    {
        var a = Assinatura.NovoTeste(Guid.NewGuid(), PlanoAssinatura.Ponto, Hoje);
        a.Suspender("Pediu para pausar", Agora);
        Assert.True(a.Bloqueada(Hoje));
        a.Reativar(Hoje);
        Assert.Equal(SituacaoAssinatura.Teste, a.Situacao); // nunca ativada e o teste ainda vale
        a.Ativar(PlanoAssinatura.Gestao, 8.5m, null, Agora);
        Assert.Equal(SituacaoAssinatura.Ativa, a.Situacao);
        Assert.False(a.Bloqueada(Hoje.AddYears(1)));
        Assert.Equal("assinatura_nao_teste", Assert.Throws<DomainException>(() => a.EstenderTeste(10, Hoje)).Codigo);
        a.Suspender("Inadimplência", Agora);
        a.Reativar(Hoje);
        Assert.Equal(SituacaoAssinatura.Ativa, a.Situacao);
        a.Cancelar("Encerrou o contrato", Agora);
        Assert.True(a.Bloqueada(Hoje));
        Assert.Equal("assinatura_cancelada", Assert.Throws<DomainException>(() => a.Suspender("x x x", Agora)).Codigo);
    }
}
