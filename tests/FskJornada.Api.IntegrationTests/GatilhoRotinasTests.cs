using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using FskJornada.Api.IntegrationTests.Infra;

namespace FskJornada.Api.IntegrationTests;

/// <summary>Sem Hangfire, um agendador externo dispara as rotinas pelo gatilho com chave.</summary>
[Collection(ColecaoBanco.Nome)]
public sealed class GatilhoRotinasTests(BancoFixture banco)
{
    private static HttpRequestMessage Gatilho(string id, string? chave)
    {
        var r = new HttpRequestMessage(HttpMethod.Post, $"/api/v1/rotinas/{id}/gatilho");
        if (chave is not null) r.Headers.Add("X-Chave-Rotina", chave);
        return r;
    }

    [Fact]
    public async Task Gatilho_exige_a_chave_e_roda_a_rotina_em_segundo_plano()
    {
        var anonimo = banco.Anonimo();
        Assert.Equal(HttpStatusCode.Unauthorized, (await anonimo.SendAsync(Gatilho("assinaturas", null))).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await anonimo.SendAsync(Gatilho("assinaturas", "chave-errada"))).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await anonimo.SendAsync(Gatilho("nao-existe", BancoFixture.ChaveGatilho))).StatusCode);

        var ok = await anonimo.SendAsync(Gatilho("assinaturas", BancoFixture.ChaveGatilho));
        Assert.Equal(HttpStatusCode.Accepted, ok.StatusCode);
        Assert.Equal("assinaturas", (await ok.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("rotina").GetString());

        // O painel do administrador mostra a execução (em memória) até ela terminar.
        var sa = await banco.ClienteDeAsync(BancoFixture.SuperAdmin);
        string? estado = null;
        for (var i = 0; i < 50 && estado != "Succeeded"; i++)
        {
            var rotinas = await sa.GetFromJsonAsync<JsonElement>("/api/v1/admin/rotinas");
            var r = rotinas.EnumerateArray().Single(x => x.GetProperty("id").GetString() == "assinaturas");
            Assert.Equal("externo", r.GetProperty("cron").GetString());
            estado = r.GetProperty("ultimoEstado").GetString();
            Assert.NotEqual("Failed", estado);
            if (estado != "Succeeded") await Task.Delay(200);
        }
        Assert.Equal("Succeeded", estado);
    }
}
