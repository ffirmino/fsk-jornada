using System.Text.Json;
using FskJornada.Domain.Comum;
using FskJornada.Domain.Core;

namespace FskJornada.Domain.Contabilidade;

/// <summary>Sistema de folha do escritório. Cada um tem o seu exportador (o arquivo de importação de eventos).</summary>
public enum SistemaFolha { Generico = 0, Dominio = 1 }

/// <summary>Como o sistema de folha lê horas: 10h30 = 10,30 (horas e minutos) ou 10,50 (decimal).</summary>
public enum FormatoHorasFolha { HorasMinutos = 1, Decimal = 2 }

/// <summary>Eventos do ponto que viram lançamento na folha. Cada escritório tem o seu código de rubrica.</summary>
public enum EventoFolha
{
    HoraExtra50 = 1, HoraExtra100 = 2, AdicionalNoturno = 3, FaltasDias = 4, FaltasHoras = 5, Atrasos = 6,
    DsrPerdidos = 7, BancoPagar = 8, BancoDescontar = 9,
}

/// <summary>Contabilidade da empresa: para onde vai o pacote do mês, em que formato e com quais códigos.</summary>
public class ConfiguracaoContabilidade : EntidadeDoTenant
{
    public const int MaxEmails = 5;

    private ConfiguracaoContabilidade() { }

    public ConfiguracaoContabilidade(string escritorio, IEnumerable<string> emails) => Atualizar(escritorio, emails, SistemaFolha.Generico,
        FormatoHorasFolha.HorasMinutos, null, new Dictionary<EventoFolha, string>(), false, 30, true);

    public string Escritorio { get; private set; } = null!;
    /// <summary>E-mails separados por ";".</summary>
    public string Emails { get; private set; } = null!;
    public SistemaFolha Sistema { get; private set; }
    public FormatoHorasFolha FormatoHoras { get; private set; } = FormatoHorasFolha.HorasMinutos;
    /// <summary>Código da empresa no sistema do escritório (no Domínio, até 10 dígitos).</summary>
    public string? CodigoEmpresa { get; private set; }
    /// <summary>JSON { "HoraExtra50": "150", ... } com o código da rubrica de cada evento.</summary>
    public string Rubricas { get; private set; } = "{}";
    public bool EnviarAoFechar { get; private set; }
    public int ValidadeLinkDias { get; private set; } = 30;
    public bool IncluirAtestados { get; private set; } = true;

    public IReadOnlyList<string> ListaEmails => Emails.Split(';', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);

    public IReadOnlyDictionary<EventoFolha, string> MapaRubricas =>
        JsonSerializer.Deserialize<Dictionary<EventoFolha, string>>(Rubricas) ?? [];

    public void Atualizar(string escritorio, IEnumerable<string> emails, SistemaFolha sistema, FormatoHorasFolha formato, string? codigoEmpresa,
                          IReadOnlyDictionary<EventoFolha, string> rubricas, bool enviarAoFechar, int validadeDias, bool incluirAtestados)
    {
        Escritorio = Garantir.Texto(escritorio, "Nome do escritório", 150);
        var lista = emails.Select(e => e?.Trim() ?? "").Where(e => e.Length > 0).Distinct(StringComparer.OrdinalIgnoreCase).ToList();
        if (lista.Count == 0) throw new DomainException("Informe ao menos um e-mail da contabilidade.", "email_obrigatorio");
        if (lista.Count > MaxEmails) throw new DomainException($"Até {MaxEmails} e-mails.", "emails_demais");
        Emails = string.Join(";", lista.Select(Usuario.NormalizarEmail));
        if (!Enum.IsDefined(sistema)) throw new DomainException("Sistema de folha inválido.", "sistema_invalido");
        if (!Enum.IsDefined(formato)) throw new DomainException("Formato de horas inválido.", "formato_invalido");
        if (validadeDias is < 1 or > 90) throw new DomainException("O link vale de 1 a 90 dias.", "validade_invalida");

        var cod = string.IsNullOrWhiteSpace(codigoEmpresa) ? null : codigoEmpresa.Trim();
        var limpas = rubricas.Where(r => !string.IsNullOrWhiteSpace(r.Value))
            .ToDictionary(r => r.Key, r => r.Value.Trim());
        foreach (var k in limpas.Keys)
            if (!Enum.IsDefined(k)) throw new DomainException("Evento de folha inválido.", "evento_invalido");
        if (sistema == SistemaFolha.Dominio)
        {
            if (cod is not null && (cod.Length > 10 || !cod.All(char.IsAsciiDigit)))
                throw new DomainException("No Domínio, o código da empresa tem até 10 dígitos.", "codigo_empresa_invalido");
            foreach (var (k, v) in limpas)
                if (v.Length > 9 || !v.All(char.IsAsciiDigit))
                    throw new DomainException($"No Domínio, a rubrica ({k}) tem até 9 dígitos.", "rubrica_invalida");
        }
        else if (limpas.Values.Any(v => v.Length > 20))
            throw new DomainException("Código de rubrica com até 20 caracteres.", "rubrica_invalida");

        Sistema = sistema;
        FormatoHoras = formato;
        CodigoEmpresa = cod;
        Rubricas = JsonSerializer.Serialize(limpas);
        EnviarAoFechar = enviarAoFechar;
        ValidadeLinkDias = validadeDias;
        IncluirAtestados = incluirAtestados;
    }
}

public enum StatusEnvio { Gerando = 1, Enviado = 2, Falhou = 3, Revogado = 4 }

/// <summary>
/// Pacote do mês enviado à contabilidade: o .zip fica guardado e o escritório baixa por um link com token
/// (só o hash fica no banco). Cada download é registrado e o escritório confirma o recebimento.
/// </summary>
public class EnvioContabilidade : EntidadeDoTenant
{
    private EnvioContabilidade() { }

    public EnvioContabilidade(string competencia, int numeroFechamento, string empresa, string escritorio, IEnumerable<string> destinatarios,
                              Guid solicitadoPor, bool automatico, string tokenHash, DateTimeOffset expiraEm)
    {
        Competencia = competencia;
        NumeroFechamento = numeroFechamento;
        Empresa = empresa;
        Escritorio = escritorio;
        Destinatarios = string.Join(";", destinatarios);
        SolicitadoPor = solicitadoPor;
        Automatico = automatico;
        TokenHash = tokenHash;
        ExpiraEm = expiraEm;
        Status = StatusEnvio.Gerando;
    }

    public string Competencia { get; private set; } = null!;
    public int NumeroFechamento { get; private set; }
    public string Empresa { get; private set; } = null!;
    public string Escritorio { get; private set; } = null!;
    public string Destinatarios { get; private set; } = null!;
    public Guid SolicitadoPor { get; private set; }
    public bool Automatico { get; private set; }
    [NaoAuditar] public string TokenHash { get; private set; } = null!;
    public DateTimeOffset ExpiraEm { get; private set; }
    public StatusEnvio Status { get; private set; }
    public string? Erro { get; private set; }
    public string? ArquivoCaminho { get; private set; }
    public long ArquivoTamanho { get; private set; }
    public string? ArquivoHash { get; private set; }
    /// <summary>JSON com nome e tamanho de cada arquivo do pacote.</summary>
    public string Conteudo { get; private set; } = "[]";
    public DateTimeOffset? EnviadoEm { get; private set; }
    public int Downloads { get; private set; }
    public DateTimeOffset? UltimoDownloadEm { get; private set; }
    public DateTimeOffset? ConfirmadoEm { get; private set; }
    public string? ConfirmadoPor { get; private set; }

    public bool Disponivel(DateTimeOffset agora) => Status == StatusEnvio.Enviado && agora < ExpiraEm && ArquivoCaminho is not null;

    public void Gerado(string caminho, long tamanho, string hash, string conteudoJson)
    {
        ArquivoCaminho = caminho;
        ArquivoTamanho = tamanho;
        ArquivoHash = hash;
        Conteudo = conteudoJson;
    }

    public void MarcarEnviado(DateTimeOffset agora)
    {
        Status = StatusEnvio.Enviado;
        EnviadoEm = agora;
        Erro = null;
    }

    public void Falhar(string erro)
    {
        Status = StatusEnvio.Falhou;
        Erro = erro.Length > 500 ? erro[..500] : erro;
    }

    /// <summary>Novo link (o anterior deixa de valer) e novo prazo.</summary>
    public void RenovarLink(string tokenHash, DateTimeOffset expiraEm)
    {
        if (Status == StatusEnvio.Revogado) throw new DomainException("Este envio foi revogado. Gere um novo pacote.", "envio_revogado");
        if (ArquivoCaminho is null) throw new DomainException("O pacote ainda não foi gerado.", "pacote_indisponivel");
        TokenHash = tokenHash;
        ExpiraEm = expiraEm;
    }

    public void Revogar()
    {
        if (Status == StatusEnvio.Revogado) return;
        Status = StatusEnvio.Revogado;
    }

    public void RegistrarDownload(DateTimeOffset agora)
    {
        Downloads++;
        UltimoDownloadEm = agora;
    }

    public void ConfirmarRecebimento(string nome, DateTimeOffset agora)
    {
        if (ConfirmadoEm is not null) return;
        ConfirmadoPor = Garantir.Texto(nome, "Nome de quem recebeu", 120);
        ConfirmadoEm = agora;
    }
}

/// <summary>Cada download do pacote (quando, de onde).</summary>
public class DownloadPacote : EntidadeDoTenant
{
    private DownloadPacote() { }

    public DownloadPacote(Guid tenantId, Guid envioId, DateTimeOffset em, string? ip, string? userAgent)
    {
        TenantId = tenantId;
        EnvioId = envioId;
        Em = em;
        Ip = ip;
        UserAgent = userAgent is { Length: > 300 } u ? u[..300] : userAgent;
    }

    public Guid EnvioId { get; private set; }
    public DateTimeOffset Em { get; private set; }
    public string? Ip { get; private set; }
    public string? UserAgent { get; private set; }
}
