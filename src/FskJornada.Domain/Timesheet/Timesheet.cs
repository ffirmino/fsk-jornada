using FskJornada.Domain.Comum;

namespace FskJornada.Domain.Timesheet;

/// <summary>Para quem o trabalho é feito (cliente externo ou a própria empresa, como "Interno").</summary>
public class Cliente : EntidadeDoTenant
{
    private Cliente() { }

    public Cliente(string nome, string? documento)
    {
        Alterar(nome, documento);
        Ativo = true;
    }

    public string Nome { get; private set; } = null!;
    public string? Documento { get; private set; }
    public bool Ativo { get; private set; }

    public void Alterar(string nome, string? documento)
    {
        Nome = Garantir.Texto(nome, "Nome do cliente", 120);
        Documento = string.IsNullOrWhiteSpace(documento) ? null : new string(documento.Where(char.IsLetterOrDigit).ToArray());
        if (Documento is { Length: > 20 }) throw new DomainException("Documento do cliente muito longo.", "documento_invalido");
    }

    public void DefinirAtivo(bool ativo) => Ativo = ativo;
}

/// <summary>Projeto de um cliente onde as horas são lançadas. Código opcional (ex.: número do contrato ou da OS).</summary>
public class Projeto : EntidadeDoTenant
{
    private Projeto() { }

    public Projeto(Guid clienteId, string nome, string? codigo, bool faturavel)
    {
        ClienteId = clienteId;
        Alterar(clienteId, nome, codigo, faturavel);
        Ativo = true;
    }

    public Guid ClienteId { get; private set; }
    public string Nome { get; private set; } = null!;
    public string? Codigo { get; private set; }
    /// <summary>Horas faturáveis ao cliente por padrão (o lançamento pode marcar uma hora como não faturável).</summary>
    public bool Faturavel { get; private set; }
    public bool Ativo { get; private set; }

    public void Alterar(Guid clienteId, string nome, string? codigo, bool faturavel)
    {
        ClienteId = clienteId;
        Nome = Garantir.Texto(nome, "Nome do projeto", 120);
        Codigo = string.IsNullOrWhiteSpace(codigo) ? null : codigo.Trim();
        if (Codigo is { Length: > 30 }) throw new DomainException("O código do projeto tem até 30 caracteres.", "codigo_invalido");
        Faturavel = faturavel;
    }

    public void DefinirAtivo(bool ativo) => Ativo = ativo;
}

/// <summary>
/// Horas de um dia num projeto, com a narrativa do que foi feito. Não substitui o ponto: a jornada vem do espelho;
/// o timesheet distribui essas horas entre projetos e é conciliado com o trabalhado de cada dia.
/// </summary>
public class LancamentoHoras : EntidadeDoTenant
{
    public const int MinimoNarrativa = 10;

    private LancamentoHoras() { }

    public LancamentoHoras(Guid colaboradorId, Guid projetoId, DateOnly data, int minutos, string narrativa, bool faturavel,
                           Guid criadoPor, DateTimeOffset agora, DateOnly hoje)
    {
        ColaboradorId = colaboradorId;
        LancadoPor = criadoPor;
        LancadoEm = agora;
        Alterar(projetoId, data, minutos, narrativa, faturavel, agora, hoje);
    }

    public Guid ColaboradorId { get; private set; }
    public Guid ProjetoId { get; private set; }
    public DateOnly Data { get; private set; }
    public int Minutos { get; private set; }
    public string Narrativa { get; private set; } = null!;
    public bool Faturavel { get; private set; }
    /// <summary>Quem lançou (o próprio colaborador ou o RH por ele).</summary>
    public Guid LancadoPor { get; private set; }
    public DateTimeOffset LancadoEm { get; private set; }
    public DateTimeOffset? AlteradoEm { get; private set; }

    public void Alterar(Guid projetoId, DateOnly data, int minutos, string narrativa, bool faturavel, DateTimeOffset agora, DateOnly hoje)
    {
        if (data > hoje) throw new DomainException("Não dá para lançar horas em dia futuro.", "data_futura");
        if (minutos is < 1 or > 24 * 60) throw new DomainException("Informe entre 0h01 e 24h00.", "minutos_invalidos");
        var n = (narrativa ?? "").Trim();
        if (n.Length < MinimoNarrativa)
            throw new DomainException($"Descreva o que foi feito (pelo menos {MinimoNarrativa} caracteres).", "narrativa_curta");
        if (n.Length > 2000) throw new DomainException("A narrativa tem até 2000 caracteres.", "narrativa_longa");
        ProjetoId = projetoId;
        Data = data;
        Minutos = minutos;
        Narrativa = n;
        Faturavel = faturavel;
        if (agora != LancadoEm) AlteradoEm = agora;
    }
}

/// <summary>Situação de um dia na conciliação timesheet × espelho.</summary>
public enum SituacaoConciliacao
{
    /// <summary>Sem trabalho e sem lançamento.</summary>
    Livre = 0,
    /// <summary>Lançado = trabalhado (dentro da tolerância).</summary>
    Conciliado = 1,
    /// <summary>Trabalhou e lançou menos (ou nada).</summary>
    FaltaLancar = 2,
    /// <summary>Lançou mais do que trabalhou.</summary>
    AcimaDoTrabalhado = 3,
}

public static class Conciliacao
{
    /// <summary>Diferença tolerada por dia (arredondamentos de quem lança em blocos de 15 min).</summary>
    public const int ToleranciaMinutos = 10;

    public static SituacaoConciliacao Do(int trabalhado, int lancado) =>
        (trabalhado, lancado) switch
        {
            (0, 0) => SituacaoConciliacao.Livre,
            _ when Math.Abs(trabalhado - lancado) <= ToleranciaMinutos => SituacaoConciliacao.Conciliado,
            _ when lancado < trabalhado => SituacaoConciliacao.FaltaLancar,
            _ => SituacaoConciliacao.AcimaDoTrabalhado,
        };
}
