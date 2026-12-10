using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using System.Text.RegularExpressions;
using FskJornada.Api.IntegrationTests.Infra;

namespace FskJornada.Api.IntegrationTests;

[Collection(ColecaoBanco.Nome)]
public sealed class PlataformaTests(BancoFixture banco)
{
    [Fact]
    public async Task Empresa_nova_comeca_em_teste_e_a_fsk_suspende_reativa_e_ativa_o_plano()
    {
        var sa = await banco.ClienteDeAsync(BancoFixture.SuperAdmin);
        var rh = await banco.ClienteDeAsync(BancoFixture.AdminA);
        Assert.Equal(HttpStatusCode.Forbidden, (await rh.GetAsync("/api/v1/plataforma/empresas")).StatusCode);

        var email = $"dono.{Guid.NewGuid():N}@cliente.test";
        var criada = await Ler(await sa.PostAsJsonAsync("/api/v1/plataforma/empresas", new
        {
            razaoSocial = "Cliente Teste Ltda", cnpj = Cnpj(), nomeFantasia = "Cliente", nomeAdmin = "Dona do Cliente", emailAdmin = email,
            plano = "Gestao", diasTeste = (int?)null,
        }));
        var empresa = criada.GetProperty("empresa");
        var id = empresa.GetProperty("id").GetGuid();
        Assert.Equal("Teste", empresa.GetProperty("situacao").GetString());
        Assert.Equal(60, empresa.GetProperty("diasRestantes").GetInt32());

        // O primeiro admin aceita o convite e entra na empresa nova.
        var link = criada.GetProperty("linkConvite").GetString()!;
        Assert.Contains(link, banco.Emails.Ultimo(email).Texto);
        var token = Uri.UnescapeDataString(Regex.Match(link, "token=(.+)$").Groups[1].Value);
        var aceite = await Ler(await banco.Anonimo().PostAsJsonAsync($"/api/v1/convites/{Uri.EscapeDataString(token)}/aceitar", new { senha = "MinhaSenha1" }));
        var dono = banco.ClienteCom(aceite.GetProperty("accessToken").GetString()!);
        var minha = await Ler(await dono.GetAsync("/api/v1/assinatura"));
        Assert.Equal("Teste", minha.GetProperty("situacao").GetString());
        Assert.False(minha.GetProperty("bloqueada").GetBoolean());

        // Em teste grava normalmente.
        await Ler(await dono.PostAsJsonAsync("/api/v1/estabelecimentos", Estab("Matriz")));

        // Suspensa: gravação recusada, leitura e marcação liberadas.
        await Ler(await sa.PostAsJsonAsync($"/api/v1/plataforma/empresas/{id}/suspender", new { motivo = "Pediu para pausar" }));
        var r = await dono.PostAsJsonAsync("/api/v1/estabelecimentos", Estab("Filial"));
        Assert.Equal(HttpStatusCode.Forbidden, r.StatusCode);
        Assert.Equal("assinatura_bloqueada", JsonDocument.Parse(await r.Content.ReadAsStringAsync()).RootElement.GetProperty("codigo").GetString());
        Assert.Equal(HttpStatusCode.OK, (await dono.GetAsync("/api/v1/estabelecimentos")).StatusCode);
        var marcar = await dono.PostAsJsonAsync("/api/v1/marcacoes", new { latitude = -23.5m, longitude = -46.6m, precisaoM = 10 });
        Assert.NotEqual("assinatura_bloqueada", Codigo(await marcar.Content.ReadAsStringAsync()));
        Assert.True((await Ler(await dono.GetAsync("/api/v1/assinatura"))).GetProperty("bloqueada").GetBoolean());

        // Reativada volta ao teste; ativada vira plano pago com o mínimo do plano.
        Assert.Equal("Teste", (await Ler(await sa.PostAsync($"/api/v1/plataforma/empresas/{id}/reativar", null))).GetProperty("situacao").GetString());
        await Ler(await dono.PostAsJsonAsync("/api/v1/estabelecimentos", Estab("Filial")));
        var ativa = await Ler(await sa.PostAsJsonAsync($"/api/v1/plataforma/empresas/{id}/ativar", new { plano = "Gestao", precoColaborador = (decimal?)null, valorMinimo = (decimal?)null }));
        Assert.Equal("Ativa", ativa.GetProperty("situacao").GetString());
        Assert.Equal(129m, ativa.GetProperty("valorMensal").GetDecimal());
        Assert.Equal("assinatura_nao_teste", Codigo(await (await sa.PostAsJsonAsync($"/api/v1/plataforma/empresas/{id}/estender", new { dias = 10 })).Content.ReadAsStringAsync()));

        var painel = await Ler(await sa.GetAsync("/api/v1/plataforma/empresas"));
        Assert.Contains(painel.GetProperty("empresas").EnumerateArray(), e => e.GetProperty("id").GetGuid() == id && e.GetProperty("usuarios").GetInt32() == 1);
        var hist = await Ler(await sa.GetAsync($"/api/v1/plataforma/empresas/{id}/historico"));
        Assert.Equal(["Ativada", "Reativada", "Suspensa", "Criada"], hist.EnumerateArray().Select(e => e.GetProperty("tipo").GetString()!).ToArray());

        // Cancelada: ninguém da empresa entra mais.
        await Ler(await sa.PostAsJsonAsync($"/api/v1/plataforma/empresas/{id}/cancelar", new { motivo = "Encerrou o contrato" }));
        var login = await banco.Anonimo().PostAsJsonAsync("/api/v1/auth/login", new { email, senha = "MinhaSenha1" });
        Assert.False(login.IsSuccessStatusCode);
    }

    private static object Estab(string nome) => new
    {
        nome, tipoDocumento = "Cnpj", documento = "11222333000181", latitude = -23.564224m, longitude = -46.652857m, raioMetros = 150,
    };

    private static string? Codigo(string corpo)
    {
        try { return JsonDocument.Parse(corpo).RootElement.TryGetProperty("codigo", out var c) ? c.GetString() : null; }
        catch (JsonException) { return null; }
    }

    private static async Task<JsonElement> Ler(HttpResponseMessage r)
    {
        Assert.True(r.IsSuccessStatusCode, $"{(int)r.StatusCode}: {await r.Content.ReadAsStringAsync()}");
        return await r.Content.ReadFromJsonAsync<JsonElement>();
    }

    private static string Cnpj()
    {
        var d = Enumerable.Range(0, 12).Select(_ => Random.Shared.Next(10)).ToList();
        int Dv(int[] pesos) { var s = d.Select((x, i) => x * pesos[i]).Sum() % 11; return s < 2 ? 0 : 11 - s; }
        d.Add(Dv([5, 4, 3, 2, 9, 8, 7, 6, 5, 4, 3, 2]));
        d.Add(Dv([6, 5, 4, 3, 2, 9, 8, 7, 6, 5, 4, 3, 2]));
        return string.Concat(d);
    }
}
