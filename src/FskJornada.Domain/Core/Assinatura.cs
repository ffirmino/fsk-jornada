using FskJornada.Domain.Comum;

namespace FskJornada.Domain.Core;

public enum PlanoAssinatura { Ponto = 1, Gestao = 2, Consultoria = 3 }

public enum SituacaoAssinatura { Teste = 1, Ativa = 2, Suspensa = 3, Cancelada = 4 }

/// <summary>
/// Assinatura da empresa na plataforma (uma por empresa). Começa em teste; a FSK ativa o plano, suspende
/// (inadimplência, pedido) ou cancela. Empresa sem assinatura cadastrada (as anteriores a este controle) não é
/// bloqueada. Bloqueio = só leitura para o RH; a marcação de ponto nunca é bloqueada.
/// </summary>
public class Assinatura : Entidade
{
    public const int DiasTestePadrao = 60;
    public const int MaxDiasTeste = 180;

    private Assinatura() { }

    public static Assinatura NovoTeste(Guid tenantId, PlanoAssinatura plano, DateOnly hoje, int dias = DiasTestePadrao)
    {
        ValidarDias(dias);
        return new Assinatura { TenantId = tenantId, Plano = plano, Situacao = SituacaoAssinatura.Teste, TesteInicio = hoje, TesteFim = hoje.AddDays(dias - 1) };
    }

    public Guid TenantId { get; private set; }
    public PlanoAssinatura Plano { get; private set; }
    public SituacaoAssinatura Situacao { get; private set; }
    public DateOnly TesteInicio { get; private set; }
    /// <summary>Último dia do teste (inclusive).</summary>
    public DateOnly TesteFim { get; private set; }
    public DateTimeOffset? AtivadaEm { get; private set; }
    public DateTimeOffset? SuspensaEm { get; private set; }
    public DateTimeOffset? CanceladaEm { get; private set; }
    /// <summary>Motivo da última suspensão ou cancelamento.</summary>
    public string? Motivo { get; private set; }
    /// <summary>Preço combinado por colaborador ativo (null = tabela do plano).</summary>
    public decimal? PrecoColaborador { get; private set; }
    public decimal? ValorMinimo { get; private set; }

    public bool TesteVencido(DateOnly hoje) => Situacao == SituacaoAssinatura.Teste && hoje > TesteFim;

    /// <summary>Só leitura: suspensa, cancelada ou teste vencido.</summary>
    public bool Bloqueada(DateOnly hoje) => Situacao is SituacaoAssinatura.Suspensa or SituacaoAssinatura.Cancelada || TesteVencido(hoje);

    public int DiasRestantesTeste(DateOnly hoje) => Situacao == SituacaoAssinatura.Teste ? Math.Max(0, TesteFim.DayNumber - hoje.DayNumber + 1) : 0;

    /// <summary>Teste por mais dias, a partir do fim atual (ou de hoje, se já venceu).</summary>
    public void EstenderTeste(int dias, DateOnly hoje)
    {
        if (Situacao != SituacaoAssinatura.Teste) throw new DomainException("Só dá para estender uma empresa em teste.", "assinatura_nao_teste");
        ValidarDias(dias);
        var base_ = TesteFim < hoje ? hoje.AddDays(-1) : TesteFim;
        var novoFim = base_.AddDays(dias);
        if (novoFim.DayNumber - TesteInicio.DayNumber + 1 > MaxDiasTeste)
            throw new DomainException($"O teste pode durar no máximo {MaxDiasTeste} dias no total.", "teste_longo");
        TesteFim = novoFim;
    }

    /// <summary>Volta a empresa para teste (ex.: cancelada que quer experimentar de novo).</summary>
    public void ReiniciarTeste(DateOnly hoje, int dias)
    {
        ValidarDias(dias);
        Situacao = SituacaoAssinatura.Teste;
        TesteInicio = hoje;
        TesteFim = hoje.AddDays(dias - 1);
        Motivo = null;
    }

    public void Ativar(PlanoAssinatura plano, decimal? precoColaborador, decimal? valorMinimo, DateTimeOffset agora)
    {
        if (!Enum.IsDefined(plano)) throw new DomainException("Plano inválido.", "plano_invalido");
        if (precoColaborador is < 0 or > 1000 || valorMinimo is < 0 or > 100000)
            throw new DomainException("Valores combinados fora do esperado.", "preco_invalido");
        Plano = plano;
        PrecoColaborador = precoColaborador;
        ValorMinimo = valorMinimo;
        Situacao = SituacaoAssinatura.Ativa;
        AtivadaEm ??= agora;
        SuspensaEm = null;
        Motivo = null;
    }

    public void Suspender(string motivo, DateTimeOffset agora)
    {
        if (Situacao == SituacaoAssinatura.Cancelada) throw new DomainException("A assinatura está cancelada.", "assinatura_cancelada");
        Motivo = Garantir.Texto(motivo, "Motivo", 300);
        Situacao = SituacaoAssinatura.Suspensa;
        SuspensaEm = agora;
    }

    /// <summary>Tira a suspensão: volta para ativa (ou para teste, se nunca foi ativada e o teste ainda vale).</summary>
    public void Reativar(DateOnly hoje)
    {
        if (Situacao is not (SituacaoAssinatura.Suspensa or SituacaoAssinatura.Cancelada))
            throw new DomainException("A assinatura não está suspensa nem cancelada.", "assinatura_nao_suspensa");
        Situacao = AtivadaEm is null && hoje <= TesteFim ? SituacaoAssinatura.Teste : SituacaoAssinatura.Ativa;
        SuspensaEm = null;
        CanceladaEm = null;
        Motivo = null;
    }

    public void Cancelar(string motivo, DateTimeOffset agora)
    {
        Motivo = Garantir.Texto(motivo, "Motivo", 300);
        Situacao = SituacaoAssinatura.Cancelada;
        CanceladaEm = agora;
    }

    private static void ValidarDias(int dias)
    {
        if (dias is < 1 or > MaxDiasTeste) throw new DomainException($"Informe de 1 a {MaxDiasTeste} dias de teste.", "dias_teste_invalido");
    }
}

/// <summary>Histórico da assinatura (quem fez o quê e quando), para a FSK e para a empresa.</summary>
public class EventoAssinatura : Entidade
{
    private EventoAssinatura() { }

    public EventoAssinatura(Guid tenantId, DateTimeOffset em, string tipo, string descricao, Guid? por)
    {
        TenantId = tenantId;
        Em = em;
        Tipo = tipo;
        Descricao = descricao.Length > 500 ? descricao[..500] : descricao;
        Por = por;
    }

    public Guid TenantId { get; private set; }
    public DateTimeOffset Em { get; private set; }
    public string Tipo { get; private set; } = null!;
    public string Descricao { get; private set; } = null!;
    public Guid? Por { get; private set; }
}
