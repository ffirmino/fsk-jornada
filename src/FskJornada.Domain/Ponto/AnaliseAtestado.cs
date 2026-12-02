using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;

namespace FskJornada.Domain.Ponto;

/// <summary>
/// O que a IA conseguiu ler no arquivo. Tudo opcional: o que não aparece no documento vem nulo.
/// Datas no calendário do atestado; horários "HH:mm". Nunca contém CID ou diagnóstico.
/// </summary>
public sealed record ExtracaoAtestado(
    bool Legivel,
    bool PareceAtestado,
    string? PacienteNome,
    DateOnly? DataEmissao,
    DateOnly? Inicio,
    DateOnly? Fim,
    int? Dias,
    TimeOnly? HoraInicio,
    TimeOnly? HoraFim,
    string? MedicoNome,
    string? Crm,
    string? CrmUf,
    bool? TemAssinatura,
    bool? TemCarimbo,
    IReadOnlyList<string> SinaisDeAdulteracao,
    string? Observacoes);

/// <param name="Grave">Grave = motivo para o RH olhar com cuidado antes de aceitar.</param>
public sealed record AlertaAtestado(string Codigo, string Mensagem, bool Grave);

public sealed record ConclusaoAnalise(ResultadoIa Resultado, IReadOnlyList<AlertaAtestado> Alertas, string Resumo);

/// <summary>
/// Compara o que a IA leu com o que o colaborador pediu. Regras fixas e testáveis: a IA só extrai,
/// quem aponta divergência é este código.
/// </summary>
public static partial class AnaliseAtestado
{
    private static readonly HashSet<string> Conectivos = ["DE", "DA", "DO", "DAS", "DOS", "E"];

    public static ConclusaoAnalise Comparar(Atestado pedido, string nomeColaborador, ExtracaoAtestado lido, DateOnly hoje)
    {
        var alertas = new List<AlertaAtestado>();
        void Grave(string c, string m) => alertas.Add(new(c, m, true));
        void Leve(string c, string m) => alertas.Add(new(c, m, false));

        if (!lido.Legivel)
            return new(ResultadoIa.Ilegivel, [new("ilegivel", "Não foi possível ler o documento (foto tremida, cortada ou escura). Peça uma nova imagem.", true)],
                "Documento ilegível.");

        if (!lido.PareceAtestado)
            Grave("nao_e_atestado", "O arquivo não parece ser um atestado médico ou declaração de comparecimento.");

        // Paciente
        if (string.IsNullOrWhiteSpace(lido.PacienteNome))
            Leve("sem_paciente", "O nome do paciente não aparece no documento.");
        else if (!MesmoNome(nomeColaborador, lido.PacienteNome))
            Grave("paciente_diferente", $"O paciente no documento é \"{lido.PacienteNome}\", não {nomeColaborador}.");

        // Período coberto pelo documento: datas explícitas, ou emissão + quantidade de dias.
        var inicioDoc = lido.Inicio ?? lido.DataEmissao;
        var fimDoc = lido.Fim ?? (inicioDoc is { } i0 && lido.Dias is > 0 ? i0.AddDays(lido.Dias.Value - 1) : null);
        if (pedido.Tipo == TipoAtestado.Afastamento)
        {
            if (lido.Dias is { } dias && dias < pedido.Dias)
                Grave("dias_a_mais", $"O documento dá {Plural(dias, "dia")} de afastamento e o pedido é de {Plural(pedido.Dias, "dia")}.");
            if (inicioDoc is { } ini && fimDoc is { } fim && (pedido.Inicio < ini || pedido.Fim > fim))
                Grave("periodo_fora", $"O pedido ({Data(pedido.Inicio)} a {Data(pedido.Fim)}) sai do período do documento ({Data(ini)} a {Data(fim)}).");
            if (lido.Dias is null && lido.Fim is null)
                Leve("sem_periodo", "O documento não deixa claro quantos dias de afastamento.");
        }
        else
        {
            var dataDoc = lido.Inicio ?? lido.DataEmissao;
            if (dataDoc is { } d && d != pedido.Inicio)
                Grave("data_diferente", $"A declaração é de {Data(d)} e o pedido é para {Data(pedido.Inicio)}.");
            if (lido.HoraInicio is { } hi && lido.HoraFim is { } hf && pedido.HoraInicio is { } pi && pedido.HoraFim is { } pf
                && (pi < hi.AddMinutes(-15) || pf > hf.AddMinutes(15)))
                Grave("horario_fora", $"A declaração cobre das {hi:HH\\:mm} às {hf:HH\\:mm}; o pedido é das {pi:HH\\:mm} às {pf:HH\\:mm}.");
            if (lido.HoraInicio is null || lido.HoraFim is null)
                Leve("sem_horario", "A declaração não traz o horário do comparecimento.");
        }

        if (lido.DataEmissao is { } emissao)
        {
            if (emissao > hoje) Grave("emissao_futura", $"Data de emissão no futuro ({Data(emissao)}).");
            else if (pedido.Inicio < emissao.AddDays(-1))
                Leve("retroativo", $"Atestado emitido em {Data(emissao)} cobrindo dias anteriores (retroativo).");
        }
        else Leve("sem_emissao", "A data de emissão não aparece no documento.");

        // Médico
        var crm = SoDigitos(lido.Crm);
        if (crm is null) Leve("sem_crm", "O CRM do médico não aparece no documento.");
        else
        {
            if (crm.Length is < 4 or > 7) Leve("crm_estranho", $"CRM \"{lido.Crm}\" fora do formato comum (4 a 7 dígitos).");
            if (SoDigitos(pedido.Crm) is { } informado && informado != crm)
                Grave("crm_diferente", $"O CRM informado ({pedido.Crm}) é diferente do documento ({lido.Crm}).");
        }
        if (lido.TemAssinatura == false) Leve("sem_assinatura", "Não foi encontrada assinatura do médico.");
        if (lido.TemCarimbo == false && lido.TemAssinatura != true) Leve("sem_carimbo", "Sem carimbo nem assinatura identificável.");

        foreach (var sinal in lido.SinaisDeAdulteracao.Where(s => !string.IsNullOrWhiteSpace(s)).Take(5))
            Grave("adulteracao", "Possível adulteração: " + sinal.Trim());

        var graves = alertas.Count(a => a.Grave);
        var resultado = graves > 0 ? ResultadoIa.Divergente : ResultadoIa.Consistente;
        var resumo = graves > 0
            ? $"{Plural(graves, "ponto")} a conferir antes de aceitar."
            : alertas.Count > 0 ? "Confere com o pedido (com observações)." : "Confere com o pedido.";
        return new(resultado, alertas, resumo);
    }

    /// <summary>
    /// Mesmo nome = primeiro nome igual e, se o documento trouxer sobrenome, ao menos um sobrenome em comum.
    /// Ignora acento, caixa e "de/da/dos". Médicos costumam abreviar ("Maria S. Oliveira").
    /// </summary>
    public static bool MesmoNome(string cadastro, string documento)
    {
        var a = Partes(cadastro);
        var b = Partes(documento);
        if (a.Count == 0 || b.Count == 0 || a[0] != b[0]) return false;
        var sobrenomesDoc = b.Skip(1).Where(p => p.Length > 1).ToList();
        return sobrenomesDoc.Count == 0 || sobrenomesDoc.Any(s => a.Skip(1).Contains(s));
    }

    private static List<string> Partes(string nome)
    {
        var semAcento = new string(nome.Normalize(NormalizationForm.FormD)
            .Where(c => CharUnicodeInfo.GetUnicodeCategory(c) != UnicodeCategory.NonSpacingMark).ToArray());
        return NaoLetra().Split(semAcento.ToUpperInvariant())
            .Where(p => p.Length > 0 && !Conectivos.Contains(p)).ToList();
    }

    private static string? SoDigitos(string? s)
    {
        if (string.IsNullOrWhiteSpace(s)) return null;
        var d = new string(s.Where(char.IsDigit).ToArray());
        return d.Length == 0 ? null : d.TrimStart('0') is { Length: > 0 } t ? t : "0";
    }

    private static string Data(DateOnly d) => d.ToString("dd/MM/yyyy", CultureInfo.InvariantCulture);
    private static string Plural(int n, string palavra) => n == 1 ? $"1 {palavra}" : $"{n} {palavra}s";

    [GeneratedRegex(@"[^A-Z]+")]
    private static partial Regex NaoLetra();
}
