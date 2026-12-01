using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using FskJornada.Api.IntegrationTests.Infra;

namespace FskJornada.Api.IntegrationTests;

[Collection(ColecaoBanco.Nome)]
public sealed class CadastrosTests(BancoFixture banco)
{
    private static string Codigo(string json) => JsonDocument.Parse(json).RootElement.GetProperty("codigo").GetString()!;

    private static async Task<JsonElement> Ler(HttpResponseMessage r)
    {
        Assert.True(r.IsSuccessStatusCode, await r.Content.ReadAsStringAsync());
        return await r.Content.ReadFromJsonAsync<JsonElement>();
    }

    [Fact]
    public async Task Fluxo_completo_equipe_colaborador_usuario_e_login_do_novo_usuario()
    {
        var admin = await banco.ClienteDeAsync(BancoFixture.AdminA);

        var estab = await Ler(await admin.PostAsJsonAsync("/api/v1/estabelecimentos",
            new { nome = "Filial Campinas", tipoDocumento = "Cnpj", documento = "11222333000181" }));
        var equipe = await Ler(await admin.PostAsJsonAsync("/api/v1/equipes", new { nome = "Financeiro" }));

        var colab = await Ler(await admin.PostAsJsonAsync("/api/v1/colaboradores", new
        {
            nome = "Beatriz Souza", cpf = "390.533.447-05", matricula = "F-001", cargo = "Analista",
            estabelecimentoId = estab.GetProperty("id").GetGuid(), equipeId = equipe.GetProperty("id").GetGuid(),
            tipoVinculo = "PJ", dataAdmissao = "2026-03-01",
        }));
        Assert.Equal("Financeiro", colab.GetProperty("equipe").GetString());
        Assert.Equal("39053344705", colab.GetProperty("cpf").GetString());

        var busca = await admin.GetFromJsonAsync<JsonElement>("/api/v1/colaboradores?busca=beatriz");
        Assert.Single(busca.EnumerateArray());

        var usuario = await Ler(await admin.PostAsJsonAsync("/api/v1/usuarios", new
        {
            nome = "Beatriz Souza", email = "beatriz@teste.local", senhaInicial = "Primeiro123",
            perfis = new[] { "Operador" }, colaboradorId = colab.GetProperty("id").GetGuid(),
        }));
        Assert.Equal("beatriz@teste.local", usuario.GetProperty("email").GetString());

        var login = await banco.Anonimo().PostAsJsonAsync("/api/v1/auth/login", new { email = "beatriz@teste.local", senha = "Primeiro123" });
        var sessao = (await login.Content.ReadFromJsonAsync<Sessao>())!;
        var eu = await banco.ClienteCom(sessao.AccessToken).GetFromJsonAsync<JsonElement>("/api/v1/auth/me");
        Assert.Equal(colab.GetProperty("id").GetGuid(), eu.GetProperty("colaboradorId").GetGuid());
    }

    [Fact]
    public async Task Cpf_duplicado_na_mesma_empresa_e_recusado()
    {
        var admin = await banco.ClienteDeAsync(BancoFixture.AdminA);
        var estab = await Ler(await admin.PostAsJsonAsync("/api/v1/estabelecimentos",
            new { nome = "Filial CPF", tipoDocumento = "Cnpj", documento = "11222333000181" }));
        object Novo() => new
        {
            nome = "Pessoa Repetida", cpf = "153.509.460-56", estabelecimentoId = estab.GetProperty("id").GetGuid(),
            tipoVinculo = "CLT", dataAdmissao = "2026-01-10",
        };

        await Ler(await admin.PostAsJsonAsync("/api/v1/colaboradores", Novo()));
        var dup = await admin.PostAsJsonAsync("/api/v1/colaboradores", Novo());

        Assert.Equal(HttpStatusCode.UnprocessableEntity, dup.StatusCode);
        Assert.Equal("cpf_duplicado", Codigo(await dup.Content.ReadAsStringAsync()));
    }

    [Fact]
    public async Task Hierarquia_de_equipes_nao_aceita_ciclo()
    {
        var admin = await banco.ClienteDeAsync(BancoFixture.AdminA);
        var pai = await Ler(await admin.PostAsJsonAsync("/api/v1/equipes", new { nome = "Operações" }));
        var filha = await Ler(await admin.PostAsJsonAsync("/api/v1/equipes",
            new { nome = "Operações Norte", equipePaiId = pai.GetProperty("id").GetGuid() }));

        var ciclo = await admin.PutAsJsonAsync($"/api/v1/equipes/{pai.GetProperty("id").GetGuid()}",
            new { nome = "Operações", equipePaiId = filha.GetProperty("id").GetGuid() });

        Assert.Equal(HttpStatusCode.UnprocessableEntity, ciclo.StatusCode);
        Assert.Equal("hierarquia_invalida", Codigo(await ciclo.Content.ReadAsStringAsync()));
    }

    [Fact]
    public async Task Tema_da_empresa_valida_cor_e_aparece_no_me()
    {
        var admin = await banco.ClienteDeAsync(BancoFixture.AdminB);
        var invalido = await admin.PutAsJsonAsync("/api/v1/empresa/tema", new { primaria = "verde", destaque = "#fff" });
        Assert.Equal("cor_invalida", Codigo(await invalido.Content.ReadAsStringAsync()));

        await Ler(await admin.PutAsJsonAsync("/api/v1/empresa/tema", new { primaria = "#1E3A5F", destaque = "#F2994A" }));
        var eu = await admin.GetFromJsonAsync<JsonElement>("/api/v1/auth/me");
        Assert.Equal("#1e3a5f", eu.GetProperty("temaEmpresa").GetProperty("primaria").GetString());
    }

    [Fact]
    public async Task Admin_nao_tira_o_proprio_perfil_de_admin()
    {
        var s = await banco.EntrarAsync(BancoFixture.AdminB);
        var c = banco.ClienteCom(s.AccessToken);
        var eu = await c.GetFromJsonAsync<JsonElement>("/api/v1/auth/me");
        var id = eu.GetProperty("usuarioId").GetGuid();

        var r = await c.PutAsJsonAsync($"/api/v1/usuarios/{id}/acesso", new { perfis = new[] { "RH" } });
        Assert.Equal("auto_rebaixamento", Codigo(await r.Content.ReadAsStringAsync()));
    }
}
