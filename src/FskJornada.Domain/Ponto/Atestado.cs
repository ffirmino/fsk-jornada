using FskJornada.Domain.Comum;

namespace FskJornada.Domain.Ponto;

/// <summary>Afastamento = um ou mais dias inteiros; Comparecimento = algumas horas num dia (consulta, exame).</summary>
public enum TipoAtestado { Afastamento = 1, Comparecimento = 2 }

public enum StatusAtestado { Pendente = 1, Aceito = 2, Recusado = 3, Cancelado = 4 }

/// <summary>Leitura do atestado pela IA. É só apoio: a decisão é sempre do RH.</summary>
public enum ResultadoIa { NaoAvaliado = 0, Avaliando = 1, Consistente = 2, Divergente = 3, Ilegivel = 4, Indisponivel = 5 }

/// <summary>
/// Atestado médico (ou declaração de comparecimento) enviado pelo colaborador para justificar ausência.
/// Não guarda CID nem diagnóstico: só o período, o médico e o arquivo. Aceito pelo RH, vira abono
/// homologado em cada dia (ou nas horas) do período.
/// </summary>
public class Atestado : EntidadeDoTenant
{
    public const int DiasMaximos = 120;
    public const int TamanhoMaximoArquivo = 5 * 1024 * 1024;

    private Atestado() { }

    public Guid ColaboradorId { get; private set; }
    public Guid EnviadoPor { get; private set; }
    public DateTimeOffset EnviadoEm { get; private set; }
    public TipoAtestado Tipo { get; private set; }
    public DateOnly Inicio { get; private set; }
    public DateOnly Fim { get; private set; }
    public TimeOnly? HoraInicio { get; private set; }
    public TimeOnly? HoraFim { get; private set; }
    public string? MedicoNome { get; private set; }
    public string? Crm { get; private set; }
    public string? Observacao { get; private set; }

    public string ArquivoNome { get; private set; } = null!;
    public string ArquivoTipo { get; private set; } = null!;
    public long ArquivoTamanho { get; private set; }
    public string ArquivoCaminho { get; private set; } = null!;
    public string ArquivoHash { get; private set; } = null!;

    public StatusAtestado Status { get; private set; }
    public Guid? DecididoPor { get; private set; }
    public DateTimeOffset? DecididoEm { get; private set; }
    public string? MotivoDecisao { get; private set; }

    public ResultadoIa ResultadoIa { get; private set; }
    /// <summary>JSON: o que a IA leu e os alertas da comparação.</summary>
    public string? AnaliseIa { get; private set; }
    public string? ModeloIa { get; private set; }
    public DateTimeOffset? AvaliadoEm { get; private set; }

    public int Dias => Fim.DayNumber - Inicio.DayNumber + 1;
    public int? MinutosComparecimento => HoraInicio is { } i && HoraFim is { } f ? (int)(f - i).TotalMinutes : null;

    public static Atestado Criar(Guid colaboradorId, Guid enviadoPor, TipoAtestado tipo, DateOnly inicio, DateOnly fim,
                                 TimeOnly? horaInicio, TimeOnly? horaFim, string? medicoNome, string? crm, string? observacao,
                                 string arquivoNome, string arquivoTipo, long arquivoTamanho, string arquivoCaminho, string arquivoHash,
                                 DateTimeOffset agora, DateOnly hoje)
    {
        if (!Enum.IsDefined(tipo)) throw new DomainException("Tipo de atestado inválido.", "atestado_tipo");
        if (fim < inicio) throw new DomainException("O fim do afastamento precisa ser no mesmo dia ou depois do início.", "atestado_periodo");
        if (fim.DayNumber - inicio.DayNumber + 1 > DiasMaximos)
            throw new DomainException($"Atestado com mais de {DiasMaximos} dias: fale com o RH (afastamento pelo INSS).", "atestado_longo");
        if (inicio > hoje.AddDays(30)) throw new DomainException("O atestado começa daqui a mais de 30 dias.", "atestado_futuro");
        if (inicio < hoje.AddDays(-90)) throw new DomainException("Atestado com mais de 90 dias: fale com o RH.", "atestado_antigo");
        if (tipo == TipoAtestado.Comparecimento)
        {
            if (inicio != fim) throw new DomainException("Declaração de comparecimento vale para um dia só.", "atestado_periodo");
            if (horaInicio is not { } hi || horaFim is not { } hf)
                throw new DomainException("Informe o horário do comparecimento (início e fim).", "atestado_horario");
            if (hf <= hi) throw new DomainException("O fim do comparecimento precisa ser depois do início.", "atestado_horario");
        }
        else if (horaInicio is not null || horaFim is not null)
        {
            throw new DomainException("Afastamento é por dias inteiros; para horas, use comparecimento.", "atestado_horario");
        }
        if (arquivoTamanho is <= 0 or > TamanhoMaximoArquivo) throw new DomainException("O arquivo precisa ter até 5 MB.", "anexo_tamanho");

        return new Atestado
        {
            ColaboradorId = colaboradorId,
            EnviadoPor = enviadoPor,
            EnviadoEm = agora,
            Tipo = tipo,
            Inicio = inicio,
            Fim = fim,
            HoraInicio = horaInicio,
            HoraFim = horaFim,
            MedicoNome = Opcional(medicoNome, "Nome do médico", 150),
            Crm = Opcional(crm, "CRM", 20),
            Observacao = Opcional(observacao, "Observação", 500),
            ArquivoNome = Garantir.Texto(Path.GetFileName(arquivoNome), "Nome do arquivo", 200),
            ArquivoTipo = arquivoTipo,
            ArquivoTamanho = arquivoTamanho,
            ArquivoCaminho = arquivoCaminho,
            ArquivoHash = arquivoHash,
            Status = StatusAtestado.Pendente,
            ResultadoIa = ResultadoIa.NaoAvaliado,
        };
    }

    public void Cancelar(Guid usuario)
    {
        if (usuario != EnviadoPor) throw new DomainException("Só quem enviou pode cancelar.", "atestado_nao_e_autor");
        ExigirPendente("cancelar");
        Status = StatusAtestado.Cancelado;
    }

    public void Aceitar(Guid rh, string? comentario, DateTimeOffset agora)
    {
        ExigirPendente("aceitar");
        Status = StatusAtestado.Aceito;
        DecididoPor = rh;
        DecididoEm = agora;
        MotivoDecisao = Opcional(comentario, "Comentário", 500);
    }

    public void Recusar(Guid rh, string motivo, DateTimeOffset agora)
    {
        ExigirPendente("recusar");
        Status = StatusAtestado.Recusado;
        DecididoPor = rh;
        DecididoEm = agora;
        MotivoDecisao = Garantir.Texto(motivo, "Motivo da recusa", 500);
    }

    public void IniciarAvaliacao() => ResultadoIa = ResultadoIa.Avaliando;

    public void RegistrarAvaliacao(ResultadoIa resultado, string analiseJson, string? modelo, DateTimeOffset agora)
    {
        ResultadoIa = resultado;
        AnaliseIa = analiseJson;
        ModeloIa = modelo;
        AvaliadoEm = agora;
    }

    private void ExigirPendente(string acao)
    {
        if (Status != StatusAtestado.Pendente)
            throw new DomainException($"Não é possível {acao}: o atestado já foi {Status.ToString().ToLowerInvariant()}.", "atestado_status_invalido");
    }

    private static string? Opcional(string? valor, string campo, int max) =>
        string.IsNullOrWhiteSpace(valor) ? null : Garantir.Texto(valor.Trim(), campo, max);
}
