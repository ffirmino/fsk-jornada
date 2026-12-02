using FskJornada.Domain.Comum;

namespace FskJornada.Domain.Ponto;

public enum TipoAjuste { Incluir = 1, Desconsiderar = 2, Abonar = 3 }

public enum StatusAjuste { PendenteGestor = 1, Aprovado = 2, Homologado = 3, Rejeitado = 4, Cancelado = 5 }

public enum AcaoAjuste { Solicitar = 1, LancarRh = 2, Cancelar = 3, Aprovar = 4, Rejeitar = 5, Homologar = 6, Anexar = 7 }

/// <summary>Quem fez a ação no workflow. O perfil e o IP vão para o histórico.</summary>
public sealed record Ator(Guid UsuarioId, string Perfil, string? Ip = null);

/// <summary>Tipos de ajuste que um motivo aceita (combináveis).</summary>
[Flags]
public enum TiposAjuste { Nenhum = 0, Incluir = 1, Desconsiderar = 2, Abonar = 4, Todos = Incluir | Desconsiderar | Abonar }

/// <summary>Motivo padronizado de ajuste (esquecimento, atestado…). Cada empresa mantém os seus.</summary>
public class MotivoAjuste : EntidadeDoTenant
{
    private MotivoAjuste() { }

    public MotivoAjuste(string descricao, TiposAjuste tipos, bool exigeAnexo)
    {
        Atualizar(descricao, tipos, exigeAnexo);
    }

    public string Descricao { get; private set; } = null!;
    public TiposAjuste TiposPermitidos { get; private set; }
    public bool ExigeAnexo { get; private set; }
    public bool Ativo { get; private set; } = true;

    public void Atualizar(string descricao, TiposAjuste tipos, bool exigeAnexo)
    {
        Descricao = Garantir.Texto(descricao, "Descrição do motivo", 120);
        if ((tipos & TiposAjuste.Todos) == TiposAjuste.Nenhum)
            throw new DomainException("Escolha ao menos um tipo de ajuste para o motivo.", "motivo_sem_tipo");
        TiposPermitidos = tipos & TiposAjuste.Todos;
        ExigeAnexo = exigeAnexo;
    }

    public void DefinirAtivo(bool ativo) => Ativo = ativo;

    public bool Permite(TipoAjuste tipo) => TiposPermitidos.HasFlag(Flag(tipo));

    public static TiposAjuste Flag(TipoAjuste t) => t switch
    {
        TipoAjuste.Incluir => TiposAjuste.Incluir,
        TipoAjuste.Desconsiderar => TiposAjuste.Desconsiderar,
        _ => TiposAjuste.Abonar,
    };

    /// <summary>Motivos criados para cada empresa nova (e para as existentes, na migration do bloco 5).</summary>
    public static IReadOnlyList<MotivoAjuste> Padrao() =>
    [
        new("Esquecimento de marcação", TiposAjuste.Incluir, false),
        new("Falha no equipamento ou no sistema", TiposAjuste.Incluir | TiposAjuste.Desconsiderar, false),
        new("Trabalho externo ou viagem", TiposAjuste.Incluir | TiposAjuste.Abonar, false),
        new("Marcação indevida ou em duplicidade", TiposAjuste.Desconsiderar, false),
        new("Atestado médico", TiposAjuste.Abonar, true),
        new("Declaração de comparecimento", TiposAjuste.Abonar, true),
        new("Folga concedida pela empresa", TiposAjuste.Abonar, false),
        new("Outros", TiposAjuste.Todos, false),
    ];
}

/// <summary>
/// Pedido de correção do ponto. A marcação original nunca muda: uma inclusão vive só aqui, uma
/// desconsideração aponta para a marcação, e o espelho combina as duas fontes.
/// Fluxo: PendenteGestor → Aprovado → Homologado; Rejeitado e Cancelado são finais.
/// Aprovado já conta no espelho ("aguardando homologação").
/// </summary>
public class Ajuste : EntidadeDoTenant
{
    public const int TamanhoMaximoAnexo = 5 * 1024 * 1024;
    private readonly List<AjusteEvento> _eventos = [];

    private Ajuste() { }

    public Guid ColaboradorId { get; private set; }
    public DateOnly DataReferencia { get; private set; }
    public TipoAjuste Tipo { get; private set; }
    /// <summary>Desconsiderar: a marcação que sai do cálculo.</summary>
    public Guid? MarcacaoId { get; private set; }
    /// <summary>Incluir: data e hora local proposta (fuso da empresa).</summary>
    public DateTime? DataHoraProposta { get; private set; }
    /// <summary>Abonar: intervalo abonado. Os dois nulos = dia inteiro.</summary>
    public TimeOnly? AbonoInicio { get; private set; }
    public TimeOnly? AbonoFim { get; private set; }
    public Guid MotivoId { get; private set; }
    public string Justificativa { get; private set; } = null!;
    public StatusAjuste Status { get; private set; }
    public Guid SolicitadoPor { get; private set; }
    public DateTimeOffset SolicitadoEm { get; private set; }
    public Guid? DecididoPor { get; private set; }
    public DateTimeOffset? DecididoEm { get; private set; }
    public string? ComentarioDecisao { get; private set; }
    public Guid? HomologadoPor { get; private set; }
    public DateTimeOffset? HomologadoEm { get; private set; }

    public string? AnexoNome { get; private set; }
    public string? AnexoTipo { get; private set; }
    public long? AnexoTamanho { get; private set; }
    public string? AnexoCaminho { get; private set; }
    public string? AnexoHash { get; private set; }

    public IReadOnlyList<AjusteEvento> Eventos => _eventos;

    /// <summary>Entra no espelho.</summary>
    public bool Vigente => Status is StatusAjuste.Aprovado or StatusAjuste.Homologado;
    /// <summary>Ainda falta alguém decidir (gestor ou RH).</summary>
    public bool Aberto => Status is StatusAjuste.PendenteGestor or StatusAjuste.Aprovado;
    public bool TemAnexo => AnexoCaminho is not null;

    /// <summary>Abono em minutos; nulo = dia inteiro.</summary>
    public int? AbonoMinutos => AbonoInicio is { } i && AbonoFim is { } f ? (int)(f - i).TotalMinutes : null;

    /// <param name="lancadoPeloRh">RH lançando direto: nasce homologado.</param>
    public static Ajuste Criar(Guid colaboradorId, DateOnly dataReferencia, TipoAjuste tipo, MotivoAjuste motivo, string justificativa,
                               Ator ator, DateTimeOffset agora, DateOnly hoje, bool lancadoPeloRh,
                               Guid? marcacaoId = null, DateTime? dataHoraProposta = null, TimeOnly? abonoInicio = null, TimeOnly? abonoFim = null)
    {
        if (!motivo.Ativo) throw new DomainException("Este motivo está inativo.", "motivo_inativo");
        if (!motivo.Permite(tipo)) throw new DomainException($"O motivo \"{motivo.Descricao}\" não serve para este tipo de ajuste.", "motivo_incompativel");
        // Exceção: abono lançado pelo RH (ex.: atestado de afastamento que segue nos próximos dias).
        if (dataReferencia > hoje && !(lancadoPeloRh && tipo == TipoAjuste.Abonar))
            throw new DomainException("Não dá para ajustar um dia que ainda não chegou.", "ajuste_futuro");

        var a = new Ajuste
        {
            ColaboradorId = colaboradorId,
            DataReferencia = dataReferencia,
            Tipo = tipo,
            MotivoId = motivo.Id,
            Justificativa = Justificar(justificativa),
            SolicitadoPor = ator.UsuarioId,
            SolicitadoEm = agora,
        };

        switch (tipo)
        {
            case TipoAjuste.Incluir:
                if (dataHoraProposta is not { } dh) throw new DomainException("Informe a data e a hora da marcação.", "ajuste_sem_hora");
                var dia = DateOnly.FromDateTime(dh);
                // Aceita a madrugada do dia seguinte (turno que vira a meia-noite).
                if (dia < dataReferencia || dia > dataReferencia.AddDays(1))
                    throw new DomainException("A marcação precisa ser no dia do ajuste (ou na madrugada seguinte).", "ajuste_hora_fora_do_dia");
                a.DataHoraProposta = new DateTime(dh.Year, dh.Month, dh.Day, dh.Hour, dh.Minute, 0, DateTimeKind.Unspecified);
                break;
            case TipoAjuste.Desconsiderar:
                a.MarcacaoId = marcacaoId ?? throw new DomainException("Escolha a marcação a desconsiderar.", "ajuste_sem_marcacao");
                break;
            case TipoAjuste.Abonar:
                if ((abonoInicio is null) != (abonoFim is null))
                    throw new DomainException("Informe início e fim do abono, ou nenhum dos dois para o dia inteiro.", "abono_incompleto");
                if (abonoInicio is { } ini && abonoFim is { } fim && fim <= ini)
                    throw new DomainException("O fim do abono precisa ser depois do início.", "abono_invalido");
                a.AbonoInicio = abonoInicio;
                a.AbonoFim = abonoFim;
                break;
        }

        if (lancadoPeloRh)
        {
            a.Status = StatusAjuste.Homologado;
            a.DecididoPor = a.HomologadoPor = ator.UsuarioId;
            a.DecididoEm = a.HomologadoEm = agora;
            a.Registrar(null, AcaoAjuste.LancarRh, ator, null, agora);
        }
        else
        {
            a.Status = StatusAjuste.PendenteGestor;
            a.Registrar(null, AcaoAjuste.Solicitar, ator, null, agora);
        }
        return a;
    }

    public void Cancelar(Ator ator, DateTimeOffset agora)
    {
        if (ator.UsuarioId != SolicitadoPor) throw new DomainException("Só quem pediu pode cancelar.", "ajuste_nao_e_autor");
        Exigir(StatusAjuste.PendenteGestor, "cancelar");
        Mudar(StatusAjuste.Cancelado, AcaoAjuste.Cancelar, ator, null, agora);
    }

    /// <param name="homologarJunto">Quem aprova também pode homologar (RH): vai direto para Homologado.</param>
    public void Aprovar(Ator ator, string? comentario, DateTimeOffset agora, bool homologarJunto, bool motivoExigeAnexo)
    {
        Exigir(StatusAjuste.PendenteGestor, "aprovar");
        if (motivoExigeAnexo && !TemAnexo)
            throw new DomainException("Este motivo exige anexo (ex.: atestado). Peça ao colaborador para anexar antes de aprovar.", "ajuste_sem_anexo");
        DecididoPor = ator.UsuarioId;
        DecididoEm = agora;
        ComentarioDecisao = Comentario(comentario);
        Mudar(StatusAjuste.Aprovado, AcaoAjuste.Aprovar, ator, ComentarioDecisao, agora);
        if (homologarJunto) Homologar(ator, null, agora);
    }

    public void Rejeitar(Ator ator, string? comentario, DateTimeOffset agora)
    {
        Exigir(StatusAjuste.PendenteGestor, "rejeitar");
        var c = Comentario(comentario) ?? throw new DomainException("Explique o motivo da rejeição.", "comentario_obrigatorio");
        DecididoPor = ator.UsuarioId;
        DecididoEm = agora;
        ComentarioDecisao = c;
        Mudar(StatusAjuste.Rejeitado, AcaoAjuste.Rejeitar, ator, c, agora);
    }

    public void Homologar(Ator ator, string? comentario, DateTimeOffset agora)
    {
        Exigir(StatusAjuste.Aprovado, "homologar");
        HomologadoPor = ator.UsuarioId;
        HomologadoEm = agora;
        Mudar(StatusAjuste.Homologado, AcaoAjuste.Homologar, ator, Comentario(comentario), agora);
    }

    public void Anexar(Ator ator, string nome, string tipo, long tamanho, string caminho, string hash, DateTimeOffset agora, bool podeTodos)
    {
        if (!podeTodos && ator.UsuarioId != SolicitadoPor) throw new DomainException("Só quem pediu pode anexar.", "ajuste_nao_e_autor");
        if (!Aberto && Status != StatusAjuste.Homologado)
            throw new DomainException("Ajuste encerrado: não aceita mais anexo.", "ajuste_encerrado");
        if (tamanho is <= 0 or > TamanhoMaximoAnexo) throw new DomainException("O anexo precisa ter até 5 MB.", "anexo_tamanho");
        AnexoNome = Garantir.Texto(Path.GetFileName(nome), "Nome do arquivo", 200);
        AnexoTipo = tipo;
        AnexoTamanho = tamanho;
        AnexoCaminho = caminho;
        AnexoHash = hash;
        Registrar(Status, AcaoAjuste.Anexar, ator, AnexoNome, agora);
    }

    // ---------- Apoio ----------

    private void Exigir(StatusAjuste esperado, string acao)
    {
        if (Status != esperado)
            throw new DomainException($"Não é possível {acao}: o ajuste está {Nome(Status)}.", "ajuste_status_invalido");
    }

    private void Mudar(StatusAjuste para, AcaoAjuste acao, Ator ator, string? comentario, DateTimeOffset agora)
    {
        var de = Status;
        Status = para;
        Registrar(de, acao, ator, comentario, agora);
    }

    private void Registrar(StatusAjuste? de, AcaoAjuste acao, Ator ator, string? comentario, DateTimeOffset agora) =>
        _eventos.Add(new AjusteEvento(Id, de, Status, acao, ator, comentario, agora));

    private static string Justificar(string? texto)
    {
        var t = Garantir.Texto(texto, "Justificativa", 1000);
        return t.Length < 5 ? throw new DomainException("Escreva uma justificativa (pelo menos 5 caracteres).", "justificativa_curta") : t;
    }

    private static string? Comentario(string? c) => string.IsNullOrWhiteSpace(c) ? null : Garantir.Texto(c, "Comentário", 1000);

    public static string Nome(StatusAjuste s) => s switch
    {
        StatusAjuste.PendenteGestor => "pendente com o gestor",
        StatusAjuste.Aprovado => "aprovado (aguardando homologação)",
        StatusAjuste.Homologado => "homologado",
        StatusAjuste.Rejeitado => "rejeitado",
        _ => "cancelado",
    };
}

/// <summary>Histórico do workflow: uma linha por transição. Só INSERT.</summary>
public class AjusteEvento : EntidadeDoTenant
{
    private AjusteEvento() { }

    internal AjusteEvento(Guid ajusteId, StatusAjuste? de, StatusAjuste para, AcaoAjuste acao, Ator ator, string? comentario, DateTimeOffset em)
    {
        AjusteId = ajusteId;
        DeStatus = de;
        ParaStatus = para;
        Acao = acao;
        UsuarioId = ator.UsuarioId;
        Perfil = ator.Perfil;
        Ip = ator.Ip;
        Comentario = comentario;
        Em = em;
    }

    public Guid AjusteId { get; private set; }
    public StatusAjuste? DeStatus { get; private set; }
    public StatusAjuste ParaStatus { get; private set; }
    public AcaoAjuste Acao { get; private set; }
    public Guid UsuarioId { get; private set; }
    public string Perfil { get; private set; } = null!;
    public string? Ip { get; private set; }
    public string? Comentario { get; private set; }
    public DateTimeOffset Em { get; private set; }
}
