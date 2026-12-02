using System.Globalization;
using System.Net.Http.Json;
using System.Text.Json;
using System.Text.Json.Nodes;
using FskJornada.Application.Abstracoes;
using FskJornada.Domain.Ponto;

namespace FskJornada.Infrastructure.Externos;

public sealed class OpcoesIa
{
    /// <summary>Chave da API da Anthropic. Vazia = leitura por IA desligada.</summary>
    public string? ChaveApi { get; set; }
    public string Modelo { get; set; } = "claude-sonnet-5-5";
    public string Url { get; set; } = "https://api.anthropic.com/v1/messages";
    public int TimeoutSegundos { get; set; } = 60;
}

/// <summary>
/// Lê o atestado com o Claude (Messages API). A resposta vem por "tool use" forçado, num formato fixo, e só com
/// campos administrativos: o esquema não tem CID nem diagnóstico, e o prompt proíbe transcrevê-los.
/// A comparação com o que o colaborador informou é feita em código (AnaliseAtestado), não pela IA.
/// </summary>
public sealed class ExtratorAtestadoClaude(HttpClient http, OpcoesIa opcoes) : IExtratorAtestado
{
    private const string Ferramenta = "registrar_atestado";

    public bool Disponivel => !string.IsNullOrWhiteSpace(opcoes.ChaveApi);
    public string Modelo => opcoes.Modelo;

    internal const string Instrucoes = """
        Você confere atestados médicos e declarações de comparecimento para o RH de uma empresa brasileira.
        Leia o documento e registre os dados com a ferramenta registrar_atestado. Regras:
        - Transcreva só o que está escrito. Campo que não aparece ou não dá para ler fica nulo; não deduza nem invente.
        - NUNCA registre CID, diagnóstico, sintomas, exames, medicamentos ou qualquer informação clínica, nem em "observacoes".
        - Datas em AAAA-MM-DD; horários em HH:MM (24 h). "Dias" é a quantidade de dias de afastamento escrita no documento.
        - Se o documento disser "por X dias a partir de hoje", o início é a data de emissão.
        - Em "sinais_de_adulteracao", liste apenas indícios visuais concretos (rasura sobre data ou número de dias, fontes
          diferentes no mesmo campo, recorte/colagem, carimbo ou assinatura digitalmente sobrepostos). Lista vazia se não houver.
        - "parece_atestado" é falso quando o arquivo não é um atestado/declaração médica (ex.: receita, foto qualquer).
        """;

    internal static readonly JsonObject Esquema = JsonNode.Parse("""
        {
          "type": "object",
          "properties": {
            "legivel": { "type": "boolean", "description": "Dá para ler o documento" },
            "parece_atestado": { "type": "boolean" },
            "paciente_nome": { "type": ["string", "null"] },
            "data_emissao": { "type": ["string", "null"], "description": "AAAA-MM-DD" },
            "inicio": { "type": ["string", "null"], "description": "AAAA-MM-DD, primeiro dia de afastamento ou dia do comparecimento" },
            "fim": { "type": ["string", "null"], "description": "AAAA-MM-DD, último dia de afastamento" },
            "dias": { "type": ["integer", "null"] },
            "hora_inicio": { "type": ["string", "null"], "description": "HH:MM, só em declaração de comparecimento" },
            "hora_fim": { "type": ["string", "null"], "description": "HH:MM" },
            "medico_nome": { "type": ["string", "null"] },
            "crm": { "type": ["string", "null"], "description": "Só os números do CRM" },
            "crm_uf": { "type": ["string", "null"], "description": "UF do CRM, duas letras" },
            "tem_assinatura": { "type": ["boolean", "null"] },
            "tem_carimbo": { "type": ["boolean", "null"] },
            "sinais_de_adulteracao": { "type": "array", "items": { "type": "string" } },
            "observacoes": { "type": ["string", "null"], "description": "Observação administrativa curta, sem dado clínico" }
          },
          "required": ["legivel", "parece_atestado", "sinais_de_adulteracao"]
        }
        """)!.AsObject();

    public async Task<ExtracaoAtestado> ExtrairAsync(byte[] conteudo, string tipoConteudo, CancellationToken ct)
    {
        if (!Disponivel) throw new InvalidOperationException("IA não configurada.");
        using var req = new HttpRequestMessage(HttpMethod.Post, opcoes.Url) { Content = JsonContent.Create(Corpo(conteudo, tipoConteudo, opcoes.Modelo)) };
        req.Headers.Add("x-api-key", opcoes.ChaveApi);
        req.Headers.Add("anthropic-version", "2023-06-01");
        using var resp = await http.SendAsync(req, ct);
        var texto = await resp.Content.ReadAsStringAsync(ct);
        if (!resp.IsSuccessStatusCode)
            throw new HttpRequestException($"API da IA respondeu {(int)resp.StatusCode}: {texto[..Math.Min(300, texto.Length)]}");
        return LerResposta(texto);
    }

    public static JsonObject Corpo(byte[] conteudo, string tipoConteudo, string modelo)
    {
        var dados = Convert.ToBase64String(conteudo);
        var arquivo = tipoConteudo == "application/pdf"
            ? new JsonObject { ["type"] = "document", ["source"] = new JsonObject { ["type"] = "base64", ["media_type"] = "application/pdf", ["data"] = dados } }
            : new JsonObject { ["type"] = "image", ["source"] = new JsonObject { ["type"] = "base64", ["media_type"] = tipoConteudo, ["data"] = dados } };
        return new JsonObject
        {
            ["model"] = modelo,
            ["max_tokens"] = 1024,
            ["system"] = Instrucoes,
            ["tools"] = new JsonArray(new JsonObject
            {
                ["name"] = Ferramenta,
                ["description"] = "Registra os dados administrativos lidos no atestado.",
                ["input_schema"] = Esquema.DeepClone(),
            }),
            ["tool_choice"] = new JsonObject { ["type"] = "tool", ["name"] = Ferramenta },
            ["messages"] = new JsonArray(new JsonObject
            {
                ["role"] = "user",
                ["content"] = new JsonArray(arquivo, new JsonObject { ["type"] = "text", ["text"] = "Leia este documento e registre os dados." }),
            }),
        };
    }

    /// <summary>Extrai o "input" do bloco tool_use da resposta da Messages API.</summary>
    public static ExtracaoAtestado LerResposta(string json)
    {
        var raiz = JsonNode.Parse(json) ?? throw new JsonException("Resposta vazia.");
        var bloco = raiz["content"]?.AsArray().FirstOrDefault(b => (string?)b?["type"] == "tool_use" && (string?)b?["name"] == Ferramenta)
                    ?? throw new JsonException("A IA não usou a ferramenta de registro.");
        var i = bloco["input"]?.AsObject() ?? throw new JsonException("Resposta sem dados.");
        return new ExtracaoAtestado(
            Legivel: Bool(i, "legivel") ?? false,
            PareceAtestado: Bool(i, "parece_atestado") ?? false,
            PacienteNome: Texto(i, "paciente_nome"),
            DataEmissao: Data(i, "data_emissao"),
            Inicio: Data(i, "inicio"),
            Fim: Data(i, "fim"),
            Dias: i["dias"] is JsonValue v && v.TryGetValue<int>(out var d) ? d : null,
            HoraInicio: Hora(i, "hora_inicio"),
            HoraFim: Hora(i, "hora_fim"),
            MedicoNome: Texto(i, "medico_nome"),
            Crm: Texto(i, "crm"),
            CrmUf: Texto(i, "crm_uf")?.ToUpperInvariant(),
            TemAssinatura: Bool(i, "tem_assinatura"),
            TemCarimbo: Bool(i, "tem_carimbo"),
            SinaisDeAdulteracao: i["sinais_de_adulteracao"] is JsonArray a
                ? a.Select(x => (string?)x).Where(x => !string.IsNullOrWhiteSpace(x)).Select(x => x!.Trim()).Take(10).ToList() : [],
            Observacoes: Texto(i, "observacoes"));
    }

    private static string? Texto(JsonObject o, string k) =>
        o[k] is JsonValue v && v.TryGetValue<string>(out var s) && !string.IsNullOrWhiteSpace(s) ? s.Trim() : null;

    private static bool? Bool(JsonObject o, string k) => o[k] is JsonValue v && v.TryGetValue<bool>(out var b) ? b : null;

    private static DateOnly? Data(JsonObject o, string k) =>
        Texto(o, k) is { } s && DateOnly.TryParseExact(s, "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out var d) ? d : null;

    private static TimeOnly? Hora(JsonObject o, string k) =>
        Texto(o, k) is { } s && TimeOnly.TryParseExact(s, ["HH:mm", "H:mm", "HH:mm:ss"], CultureInfo.InvariantCulture, DateTimeStyles.None, out var t) ? t : null;
}
