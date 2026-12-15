using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using System.Text.RegularExpressions;
using FskJornada.Api.IntegrationTests.Infra;

namespace FskJornada.Api.IntegrationTests;

/// <summary>"Esqueci minha senha": pedido anônimo, link de uso único, sessões encerradas e link gerado pelo administrador.</summary>
[Collection(ColecaoBanco.Nome)]
public sealed class RedefinicaoSenhaTests(BancoFixture banco)
{
    private const string Email = "esqueci@teste.local";
    private const string SenhaNova = "SenhaNova2026";

    private static async Task<JsonElement> Ler(HttpResponseMessage r)
    {
        Assert.True(r.IsSuccessStatusCode, $"{(int)r.StatusCode}: {await r.Content.ReadAsStringAsync()}");
        return r.Content.Headers.ContentLength == 0 ? default : await r.Content.ReadFromJsonAsync<JsonElement>();
    }

    private static string Token(string texto) =>
        Uri.UnescapeDataString(Regex.Match(texto, @"redefinir-senha\?token=([^\s""<]+)").Groups[1].Value);

    /// <summary>Pessoa nova, criada pelo convite, para não mexer na senha dos usuários dos outros testes.</summary>
    private async Task CriarPessoaAsync(string email)
    {
        var admin = await banco.ClienteDeAsync(BancoFixture.AdminA);
        var convite = await Ler(await admin.PostAsJsonAsync("/api/v1/usuarios/convites",
            new { nome = "Pessoa Esquecida", email, perfis = new[] { "Operador" } }));
        var token = Uri.UnescapeDataString(Regex.Match(convite.GetProperty("link").GetString()!, "token=(.+)$").Groups[1].Value);
        await Ler(await banco.Anonimo().PostAsJsonAsync($"/api/v1/convites/{Uri.EscapeDataString(token)}/aceitar", new { senha = BancoFixture.Senha }));
    }

    [Fact]
    public async Task Esqueci_minha_senha_do_pedido_ate_entrar_com_a_senha_nova()
    {
        await CriarPessoaAsync(Email);
        var anonimo = banco.Anonimo();

        // Sessão aberta com a senha antiga (app ou extensão): deve cair depois da troca.
        var antiga = await Ler(await anonimo.PostAsJsonAsync("/api/v1/auth/login", new { email = Email, senha = BancoFixture.Senha }));
        var refreshAntigo = antiga.GetProperty("refreshToken").GetString();

        // E-mail que não existe: mesma resposta, nenhum e-mail.
        var antes = banco.Emails.Todos().Count;
        var semConta = await anonimo.PostAsJsonAsync("/api/v1/auth/esqueci-senha", new { email = "ninguem@teste.local" });
        Assert.Equal(HttpStatusCode.Accepted, semConta.StatusCode);
        Assert.Equal(antes, banco.Emails.Todos().Count);

        // Pedido de verdade: chega o link.
        var pedido = await anonimo.PostAsJsonAsync("/api/v1/auth/esqueci-senha", new { email = "  ESQUECI@teste.local " });
        Assert.Equal(HttpStatusCode.Accepted, pedido.StatusCode);
        var mensagem = banco.Emails.Ultimo(Email);
        Assert.Contains("senha nova", mensagem.Assunto);
        Assert.Contains("http://portal.teste/redefinir-senha?token=", mensagem.Texto);
        var token = Token(mensagem.Texto);

        // Pedido repetido logo em seguida não manda outro e-mail.
        var qtd = banco.Emails.Todos().Count(m => m.Para == Email);
        Assert.Equal(HttpStatusCode.Accepted, (await anonimo.PostAsJsonAsync("/api/v1/auth/esqueci-senha", new { email = Email })).StatusCode);
        Assert.Equal(qtd, banco.Emails.Todos().Count(m => m.Para == Email));

        // Página pública mostra o e-mail mascarado.
        var publico = await Ler(await anonimo.GetAsync($"/api/v1/auth/redefinir-senha/{Uri.EscapeDataString(token)}"));
        Assert.Equal("es***@teste.local", publico.GetProperty("emailMascarado").GetString());

        // Senha fraca é recusada e não gasta o link.
        var fraca = await anonimo.PostAsJsonAsync($"/api/v1/auth/redefinir-senha/{Uri.EscapeDataString(token)}", new { senha = "12345678" });
        Assert.Equal(HttpStatusCode.UnprocessableEntity, fraca.StatusCode);
        Assert.Contains("senha_fraca", await fraca.Content.ReadAsStringAsync());

        var ok = await anonimo.PostAsJsonAsync($"/api/v1/auth/redefinir-senha/{Uri.EscapeDataString(token)}", new { senha = SenhaNova });
        Assert.Equal(HttpStatusCode.NoContent, ok.StatusCode);
        Assert.Contains("foi trocada", banco.Emails.Ultimo(Email).Assunto);

        // Link já usado não serve de novo.
        var reuso = await anonimo.PostAsJsonAsync($"/api/v1/auth/redefinir-senha/{Uri.EscapeDataString(token)}", new { senha = "OutraSenha99" });
        Assert.Equal(HttpStatusCode.UnprocessableEntity, reuso.StatusCode);
        Assert.Contains("redefinicao_invalida", await reuso.Content.ReadAsStringAsync());

        // A sessão antiga caiu; a senha antiga não entra; a nova entra.
        var refresh = await anonimo.PostAsJsonAsync("/api/v1/auth/refresh", new { refreshToken = refreshAntigo });
        Assert.Equal(HttpStatusCode.Unauthorized, refresh.StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized,
            (await anonimo.PostAsJsonAsync("/api/v1/auth/login", new { email = Email, senha = BancoFixture.Senha })).StatusCode);
        await Ler(await anonimo.PostAsJsonAsync("/api/v1/auth/login", new { email = Email, senha = SenhaNova }));
    }

    [Fact]
    public async Task Administrador_gera_o_link_e_operador_nao_pode()
    {
        const string outro = "esqueci.admin@teste.local";
        await CriarPessoaAsync(outro);
        var admin = await banco.ClienteDeAsync(BancoFixture.AdminA);
        var usuarios = await admin.GetFromJsonAsync<JsonElement>("/api/v1/usuarios");
        var id = usuarios.EnumerateArray().Single(u => u.GetProperty("email").GetString() == outro).GetProperty("id").GetString();

        var operador = await banco.ClienteDeAsync(BancoFixture.OperadorA);
        Assert.Equal(HttpStatusCode.Forbidden, (await operador.PostAsync($"/api/v1/usuarios/{id}/redefinir-senha", null)).StatusCode);

        // Administrador de outra empresa não acha a pessoa.
        var adminB = await banco.ClienteDeAsync(BancoFixture.AdminB);
        Assert.Equal(HttpStatusCode.NotFound, (await adminB.PostAsync($"/api/v1/usuarios/{id}/redefinir-senha", null)).StatusCode);

        var gerado = await Ler(await admin.PostAsync($"/api/v1/usuarios/{id}/redefinir-senha", null));
        var link = gerado.GetProperty("link").GetString()!;
        Assert.True(gerado.GetProperty("emailEnviado").GetBoolean());
        Assert.True(gerado.GetProperty("expiraEm").GetDateTimeOffset() > DateTimeOffset.UtcNow.AddHours(23));

        // Gerar de novo invalida o link anterior.
        var segundo = await Ler(await admin.PostAsync($"/api/v1/usuarios/{id}/redefinir-senha", null));
        var anonimo = banco.Anonimo();
        Assert.Equal(HttpStatusCode.UnprocessableEntity,
            (await anonimo.GetAsync($"/api/v1/auth/redefinir-senha/{Uri.EscapeDataString(Token(link))}")).StatusCode);

        await Ler(await anonimo.PostAsJsonAsync(
            $"/api/v1/auth/redefinir-senha/{Uri.EscapeDataString(Token(segundo.GetProperty("link").GetString()!))}", new { senha = SenhaNova }));
        await Ler(await anonimo.PostAsJsonAsync("/api/v1/auth/login", new { email = outro, senha = SenhaNova }));
    }
}
