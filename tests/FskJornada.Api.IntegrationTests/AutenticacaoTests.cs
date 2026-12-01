using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using FskJornada.Api.IntegrationTests.Infra;

namespace FskJornada.Api.IntegrationTests;

[Collection(ColecaoBanco.Nome)]
public sealed class AutenticacaoTests(BancoFixture banco)
{
    private async Task<JsonElement> Eu(HttpClient c) =>
        await c.GetFromJsonAsync<JsonElement>("/api/v1/auth/me");

    [Fact]
    public async Task Login_valido_entrega_tokens_e_me_traz_perfis_e_permissoes()
    {
        var s = await banco.EntrarAsync("ADMIN.A@teste.local".ToLowerInvariant());
        Assert.False(string.IsNullOrEmpty(s.AccessToken));
        Assert.False(string.IsNullOrEmpty(s.RefreshToken));
        Assert.Equal(banco.EmpresaA, s.TenantId);

        var eu = await Eu(banco.ClienteCom(s.AccessToken));
        var perfis = eu.GetProperty("perfis").EnumerateArray().Select(p => p.GetString()).ToList();
        var permissoes = eu.GetProperty("permissoes").EnumerateArray().Select(p => p.GetString()).ToList();
        Assert.Contains("Admin", perfis);
        Assert.Contains("usuarios.gerenciar", permissoes);
        Assert.Contains("ajuste.homologar", permissoes); // veio do perfil RH
    }

    [Fact]
    public async Task Senha_errada_e_email_inexistente_dao_a_mesma_resposta()
    {
        var errada = await banco.Anonimo().PostAsJsonAsync("/api/v1/auth/login", new { email = BancoFixture.AdminB, senha = "errada123" });
        var inexistente = await banco.Anonimo().PostAsJsonAsync("/api/v1/auth/login", new { email = "ninguem@teste.local", senha = "errada123" });

        Assert.Equal(HttpStatusCode.Unauthorized, errada.StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, inexistente.StatusCode);
        Assert.Contains("credenciais_invalidas", await errada.Content.ReadAsStringAsync());
        Assert.Contains("credenciais_invalidas", await inexistente.Content.ReadAsStringAsync());
    }

    [Fact]
    public async Task Cinco_falhas_seguidas_bloqueiam_a_conta_mesmo_com_a_senha_certa()
    {
        for (var i = 0; i < 5; i++)
            await banco.Anonimo().PostAsJsonAsync("/api/v1/auth/login", new { email = BancoFixture.Bloqueio, senha = "errada123" });

        var certa = await banco.Anonimo().PostAsJsonAsync("/api/v1/auth/login", new { email = BancoFixture.Bloqueio, senha = BancoFixture.Senha });
        Assert.Equal((HttpStatusCode)423, certa.StatusCode);
        Assert.Contains("conta_bloqueada", await certa.Content.ReadAsStringAsync());
    }

    [Fact]
    public async Task Refresh_rotaciona_e_reuso_derruba_a_sessao_inteira()
    {
        var s1 = await banco.EntrarAsync(BancoFixture.AdminA);

        var r2 = await banco.Anonimo().PostAsJsonAsync("/api/v1/auth/refresh", new { refreshToken = s1.RefreshToken });
        r2.EnsureSuccessStatusCode();
        var s2 = (await r2.Content.ReadFromJsonAsync<Sessao>())!;
        Assert.NotEqual(s1.RefreshToken, s2.RefreshToken);

        // Alguém reapresenta o token antigo (roubo): recusado...
        var reuso = await banco.Anonimo().PostAsJsonAsync("/api/v1/auth/refresh", new { refreshToken = s1.RefreshToken });
        Assert.Equal(HttpStatusCode.Unauthorized, reuso.StatusCode);

        // ...e o token novo, da mesma família, também morre.
        var depois = await banco.Anonimo().PostAsJsonAsync("/api/v1/auth/refresh", new { refreshToken = s2.RefreshToken });
        Assert.Equal(HttpStatusCode.Unauthorized, depois.StatusCode);
    }

    [Fact]
    public async Task Logout_invalida_o_refresh()
    {
        var s = await banco.EntrarAsync(BancoFixture.AdminA);
        (await banco.Anonimo().PostAsJsonAsync("/api/v1/auth/logout", new { refreshToken = s.RefreshToken })).EnsureSuccessStatusCode();

        var r = await banco.Anonimo().PostAsJsonAsync("/api/v1/auth/refresh", new { refreshToken = s.RefreshToken });
        Assert.Equal(HttpStatusCode.Unauthorized, r.StatusCode);
    }

    [Fact]
    public async Task Portal_recebe_refresh_em_cookie_httponly_e_nao_no_corpo()
    {
        var resp = await banco.Anonimo().PostAsJsonAsync("/api/v1/auth/login",
            new { email = BancoFixture.AdminA, senha = BancoFixture.Senha, usarCookie = true });
        resp.EnsureSuccessStatusCode();

        var cookie = resp.Headers.GetValues("Set-Cookie").Single(c => c.StartsWith("fsk_refresh="));
        Assert.Contains("httponly", cookie, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("samesite=strict", cookie, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("path=/api/v1/auth", cookie, StringComparison.OrdinalIgnoreCase);
        Assert.Null((await resp.Content.ReadFromJsonAsync<Sessao>())!.RefreshToken);
    }

    [Fact]
    public async Task Operador_nao_acessa_cadastros()
    {
        var c = await banco.ClienteDeAsync(BancoFixture.OperadorA);
        Assert.Equal(HttpStatusCode.Forbidden, (await c.GetAsync("/api/v1/colaboradores")).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await c.GetAsync("/api/v1/usuarios")).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await c.GetAsync("/api/v1/auth/me")).StatusCode);
    }

    [Fact]
    public async Task Troca_de_empresa_so_para_empresas_do_usuario()
    {
        var multi = await banco.EntrarAsync(BancoFixture.Multi, banco.EmpresaA);
        var troca = await banco.ClienteCom(multi.AccessToken)
            .PostAsJsonAsync("/api/v1/auth/trocar-empresa", new { tenantId = banco.EmpresaB, refreshToken = multi.RefreshToken });
        troca.EnsureSuccessStatusCode();
        var novaSessao = (await troca.Content.ReadFromJsonAsync<Sessao>())!;
        var eu = await Eu(banco.ClienteCom(novaSessao.AccessToken));
        Assert.Equal(banco.EmpresaB, eu.GetProperty("empresaAtiva").GetProperty("id").GetGuid());
        Assert.Equal(2, eu.GetProperty("empresas").GetArrayLength());

        var operador = await banco.ClienteDeAsync(BancoFixture.OperadorA);
        var negado = await operador.PostAsJsonAsync("/api/v1/auth/trocar-empresa", new { tenantId = banco.EmpresaB });
        Assert.Equal(HttpStatusCode.Forbidden, negado.StatusCode);
    }

    [Fact]
    public async Task Token_de_outra_empresa_nao_le_dados_da_primeira()
    {
        var multiB = await banco.ClienteDeAsync(BancoFixture.Multi, banco.EmpresaB);
        var adminA = await banco.ClienteDeAsync(BancoFixture.AdminA);
        var equipe = await adminA.PostAsJsonAsync("/api/v1/equipes", new { nome = "Só da A" });
        equipe.EnsureSuccessStatusCode();

        var listaB = await multiB.GetFromJsonAsync<JsonElement>("/api/v1/equipes");
        Assert.DoesNotContain(listaB.EnumerateArray(), e => e.GetProperty("nome").GetString() == "Só da A");
    }
}

[Collection(ColecaoBanco.Nome)]
public sealed class LoginSimultaneoTests(BancoFixture banco)
{
    [Fact]
    public async Task Varios_logins_do_mesmo_usuario_ao_mesmo_tempo_funcionam()
    {
        var sessoes = await Task.WhenAll(Enumerable.Range(0, 8).Select(_ => banco.EntrarAsync(BancoFixture.AdminA)));
        Assert.All(sessoes, s => Assert.False(string.IsNullOrEmpty(s.AccessToken)));
    }
}
