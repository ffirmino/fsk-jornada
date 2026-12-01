using FskJornada.Domain.Comum;

namespace FskJornada.Domain.Ponto;

public enum StatusPeriodo { Aberto = 1, EmFechamento = 2, Fechado = 3 }

/// <summary>
/// Período de apuração de uma competência. Só existe no banco a partir do primeiro movimento de
/// fechamento; antes disso o período é "aberto" por definição.
/// Aberto → EmFechamento (bloqueia novas solicitações) → Fechado (bloqueia tudo e congela o espelho).
/// Reabrir volta para Aberto, com motivo; as fotos anteriores continuam guardadas.
/// </summary>
public class PeriodoApuracao : EntidadeDoTenant
{
    private PeriodoApuracao() { }

    public PeriodoApuracao(DateOnly competencia, DateOnly inicio, DateOnly fim)
    {
        Competencia = new DateOnly(competencia.Year, competencia.Month, 1);
        DataInicio = inicio;
        DataFim = fim;
        Status = StatusPeriodo.Aberto;
    }

    /// <summary>1º dia do mês da competência.</summary>
    public DateOnly Competencia { get; private set; }
    public DateOnly DataInicio { get; private set; }
    public DateOnly DataFim { get; private set; }
    public StatusPeriodo Status { get; private set; }
    public Guid? FechadoPor { get; private set; }
    public DateTimeOffset? FechadoEm { get; private set; }
    /// <summary>SHA-256 do conjunto das fotos do espelho deste fechamento.</summary>
    public string? HashFechamento { get; private set; }
    /// <summary>Quantas vezes já foi fechado (a foto vigente é a do último).</summary>
    public int NumeroFechamento { get; private set; }
    public string? MotivoReabertura { get; private set; }
    public Guid? ReabertoPor { get; private set; }
    public DateTimeOffset? ReabertoEm { get; private set; }

    public bool AceitaSolicitacao => Status == StatusPeriodo.Aberto;
    public bool AceitaDecisao => Status != StatusPeriodo.Fechado;

    public void IniciarFechamento()
    {
        if (Status != StatusPeriodo.Aberto) throw new DomainException("O período não está aberto.", "periodo_status_invalido");
        Status = StatusPeriodo.EmFechamento;
    }

    public void Fechar(Guid usuario, DateTimeOffset agora, DateOnly hoje, string hash)
    {
        if (Status == StatusPeriodo.Fechado) throw new DomainException("O período já está fechado.", "periodo_status_invalido");
        if (DataFim >= hoje) throw new DomainException($"O período só pode ser fechado depois de {DataFim:dd/MM/yyyy}.", "periodo_em_curso");
        Status = StatusPeriodo.Fechado;
        FechadoPor = usuario;
        FechadoEm = agora;
        HashFechamento = hash;
        NumeroFechamento++;
    }

    public void Reabrir(Guid usuario, string motivo, DateTimeOffset agora)
    {
        if (Status == StatusPeriodo.Aberto) throw new DomainException("O período já está aberto.", "periodo_status_invalido");
        MotivoReabertura = Garantir.Texto(motivo, "Motivo da reabertura", 500);
        ReabertoPor = usuario;
        ReabertoEm = agora;
        Status = StatusPeriodo.Aberto;
    }

    /// <summary>
    /// Datas de uma competência. Dia de início 1 = mês civil. Outro dia (ex.: 21) = do dia 21 do mês
    /// anterior ao dia 20 do mês da competência (competência 2026-11 = 21/10 a 20/11).
    /// </summary>
    public static (DateOnly Inicio, DateOnly Fim) Intervalo(DateOnly competencia, int diaInicio)
    {
        var mes = new DateOnly(competencia.Year, competencia.Month, 1);
        if (diaInicio <= 1) return (mes, mes.AddMonths(1).AddDays(-1));
        var anterior = mes.AddMonths(-1);
        return (new DateOnly(anterior.Year, anterior.Month, diaInicio), new DateOnly(mes.Year, mes.Month, diaInicio - 1));
    }

    /// <summary>Competência a que uma data pertence.</summary>
    public static DateOnly CompetenciaDe(DateOnly data, int diaInicio)
    {
        var mes = new DateOnly(data.Year, data.Month, 1);
        return diaInicio > 1 && data.Day >= diaInicio ? mes.AddMonths(1) : mes;
    }
}

/// <summary>Foto do espelho de um colaborador num fechamento. Imutável (só INSERT).</summary>
public class EspelhoFechado : EntidadeDoTenant
{
    private EspelhoFechado() { }

    public EspelhoFechado(Guid periodoId, int numeroFechamento, Guid colaboradorId, string dados, string hash)
    {
        PeriodoId = periodoId;
        NumeroFechamento = numeroFechamento;
        ColaboradorId = colaboradorId;
        Dados = dados;
        Hash = hash;
    }

    public Guid PeriodoId { get; private set; }
    public int NumeroFechamento { get; private set; }
    public Guid ColaboradorId { get; private set; }
    /// <summary>O espelho completo em JSON, como foi exibido no fechamento.</summary>
    public string Dados { get; private set; } = null!;
    public string Hash { get; private set; } = null!;
}
