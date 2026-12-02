using System.Text.Json.Nodes;
using FskJornada.Infrastructure.Externos;

namespace FskJornada.Api.IntegrationTests;

public sealed class ExtratorAtestadoClaudeTests
{
    [Fact]
    public void Pedido_forca_a_ferramenta_e_manda_pdf_como_documento()
    {
        var corpo = ExtratorAtestadoClaude.Corpo("%PDF"u8.ToArray(), "application/pdf", "claude-x");
        Assert.Equal("claude-x", (string?)corpo["model"]);
        Assert.Equal("registrar_atestado", (string?)corpo["tool_choice"]!["name"]);
        var conteudo = corpo["messages"]![0]!["content"]!.AsArray();
        Assert.Equal("document", (string?)conteudo[0]!["type"]);
        Assert.Equal("JVBERg==", (string?)conteudo[0]!["source"]!["data"]);
        // O esquema não tem campo para CID/diagnóstico.
        var campos = corpo["tools"]![0]!["input_schema"]!["properties"]!.AsObject().Select(p => p.Key).ToList();
        Assert.DoesNotContain(campos, c => c.Contains("cid") || c.Contains("diagn"));

        var imagem = ExtratorAtestadoClaude.Corpo([0xFF, 0xD8, 0xFF], "image/jpeg", "claude-x");
        Assert.Equal("image/jpeg", (string?)imagem["messages"]![0]!["content"]![0]!["source"]!["media_type"]);
    }

    [Fact]
    public void Resposta_com_tool_use_vira_extracao()
    {
        var json = new JsonObject
        {
            ["content"] = new JsonArray(
                new JsonObject { ["type"] = "text", ["text"] = "Vou registrar." },
                new JsonObject
                {
                    ["type"] = "tool_use", ["name"] = "registrar_atestado",
                    ["input"] = JsonNode.Parse("""
                        { "legivel": true, "parece_atestado": true, "paciente_nome": " Marina Souza ", "data_emissao": "2026-11-10",
                          "inicio": "2026-11-10", "fim": null, "dias": 3, "hora_inicio": "9:05", "hora_fim": "lixo",
                          "medico_nome": "Dr. João", "crm": "123.456", "crm_uf": "sp", "tem_assinatura": true, "tem_carimbo": null,
                          "sinais_de_adulteracao": ["", "rasura na data"], "observacoes": "" }
                        """),
                }),
        }.ToJsonString();
        var e = ExtratorAtestadoClaude.LerResposta(json);
        Assert.True(e.Legivel);
        Assert.Equal("Marina Souza", e.PacienteNome);
        Assert.Equal(new DateOnly(2026, 11, 10), e.Inicio);
        Assert.Null(e.Fim);
        Assert.Equal(3, e.Dias);
        Assert.Equal(new TimeOnly(9, 5), e.HoraInicio);
        Assert.Null(e.HoraFim);
        Assert.Equal("SP", e.CrmUf);
        Assert.Null(e.TemCarimbo);
        Assert.Equal(["rasura na data"], e.SinaisDeAdulteracao);
        Assert.Null(e.Observacoes);

        Assert.Throws<System.Text.Json.JsonException>(() => ExtratorAtestadoClaude.LerResposta("""{"content":[{"type":"text","text":"oi"}]}"""));
    }
}
