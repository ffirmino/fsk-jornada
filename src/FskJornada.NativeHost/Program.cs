using System.Buffers.Binary;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;

// Protocolo do Chrome Native Messaging: cada mensagem é um inteiro de 4 bytes (little-endian, tamanho)
// seguido de JSON em UTF-8, nos dois sentidos. O Chrome abre o processo, troca mensagens e fecha.
// Só responde a { "acao": "info" }; não lê arquivos nem executa nada.

using var entrada = Console.OpenStandardInput();
using var saida = Console.OpenStandardOutput();

while (Ler(entrada) is { } msg)
{
    JsonObject resposta = msg["acao"]?.GetValue<string>() switch
    {
        "info" => new JsonObject
        {
            ["hostname"] = Environment.MachineName,
            ["usuario"] = Environment.UserName,
            ["dominio"] = Environment.UserDomainName,
            ["versao"] = "1.0.0",
        },
        _ => new JsonObject { ["erro"] = "acao_desconhecida" },
    };
    Escrever(saida, resposta);
}

static JsonNode? Ler(Stream s)
{
    Span<byte> cabecalho = stackalloc byte[4];
    if (s.ReadAtLeast(cabecalho, 4, throwOnEndOfStream: false) < 4) return null;
    var tamanho = BinaryPrimitives.ReadInt32LittleEndian(cabecalho);
    if (tamanho is <= 0 or > 1024 * 1024) return null;
    var corpo = new byte[tamanho];
    if (s.ReadAtLeast(corpo, tamanho, throwOnEndOfStream: false) < tamanho) return null;
    try { return JsonNode.Parse(corpo); } catch (JsonException) { return new JsonObject(); }
}

static void Escrever(Stream s, JsonNode json)
{
    var corpo = Encoding.UTF8.GetBytes(json.ToJsonString());
    Span<byte> cabecalho = stackalloc byte[4];
    BinaryPrimitives.WriteInt32LittleEndian(cabecalho, corpo.Length);
    s.Write(cabecalho);
    s.Write(corpo);
    s.Flush();
}
