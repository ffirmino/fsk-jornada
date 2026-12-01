using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using FskJornada.Api.IntegrationTests.Infra;
using Npgsql;

namespace FskJornada.Api.IntegrationTests;

[Collection(ColecaoBanco.Nome)]
public sealed class MarcacaoTests(BancoFixture banco)
{
    private static int _seq;

    /// <summary>Colaborador novo na empresa A, com login, perto da cerca da Paulista e um dispositivo autorizado.</summary>
    private async Task<(HttpClient Cliente, string Dispositivo, Guid ColaboradorId)> FuncionarioAsync()
    {
        var admin = await banco.ClienteDeAsync(BancoFixture.AdminA);
        var n = Interlocked.Increment(ref _seq);
        var estab = await Ler(await admin.PostAsJsonAsync("/api/v1/estabelecimentos", new
        {
            nome = $"Paulista {n}", tipoDocumento = "Cnpj", documento = "11222333000181",
            latitude = -23.564224m, longitude = -46.652857m, raioMetros = 150,
        }));
        var colab = await Ler(await admin.PostAsJsonAsync("/api/v1/colaboradores", new
        {
            nome = $"Marcador {n}", cpf = Cpf(), estabelecimentoId = estab.GetProperty("id").GetGuid(),
            tipoVinculo = "CLT", dataAdmissao = "2026-01-05",
        }));
        var email = $"marcador{n}.{Guid.NewGuid():N}@teste.local";
        await Ler(await admin.PostAsJsonAsync("/api/v1/usuarios", new
        {
            nome = $"Marcador {n}", email, senhaInicial = "Marcar2026", perfis = new[] { "Operador" },
            colaboradorId = colab.GetProperty("id").GetGuid(),
        }));
        var login = await Ler(await banco.Anonimo().PostAsJsonAsync("/api/v1/auth/login", new { email, senha = "Marcar2026" }));
        var cliente = banco.ClienteCom(login.GetProperty("accessToken").GetString()!);
        var disp = await Ler(await cliente.PostAsJsonAsync("/api/v1/dispositivos", new { nome = "Chrome de teste", tipo = "Extensao" }));
        return (cliente, disp.GetProperty("token").GetString()!, colab.GetProperty("id").GetGuid());
    }

    private static Task<HttpResponseMessage> Marcar(HttpClient c, string? dispositivo, decimal lat = -23.5643m, decimal lon = -46.6529m, Guid? chave = null)
    {
        var req = new HttpRequestMessage(HttpMethod.Post, "/api/v1/marcacoes")
        {
            Content = JsonContent.Create(new { latitude = lat, longitude = lon, precisaoM = 20, hostname = "NB-TESTE" }),
        };
        if (dispositivo is not null) req.Headers.Add("X-Dispositivo-Token", dispositivo);
        if (chave is not null) req.Headers.Add("Idempotency-Key", chave.ToString());
        return c.SendAsync(req);
    }

    private static async Task<JsonElement> Ler(HttpResponseMessage r)
    {
        Assert.True(r.IsSuccessStatusCode, $"{(int)r.StatusCode}: {await r.Content.ReadAsStringAsync()}");
        return await r.Content.ReadFromJsonAsync<JsonElement>();
    }

    private static string Codigo(string json) => JsonDocument.Parse(json).RootElement.GetProperty("codigo").GetString()!;

    private static string Cpf()
    {
        var d = new int[11];
        var r = Random.Shared;
        for (var i = 0; i < 9; i++) d[i] = r.Next(10);
        d[0] = 1 + r.Next(9);
        for (var t = 9; t < 11; t++)
        {
            var soma = 0;
            for (var i = 0; i < t; i++) soma += d[i] * (t + 1 - i);
            var resto = soma % 11;
            d[t] = resto < 2 ? 0 : 11 - resto;
        }
        return string.Concat(d);
    }

    private async Task<JsonElement> Cadeia(Guid colaboradorId) =>
        await (await banco.ClienteDeAsync(BancoFixture.AdminA)).GetFromJsonAsync<JsonElement>($"/api/v1/marcacoes/cadeia/{colaboradorId}");

    [Fact]
    public async Task Sem_dispositivo_autorizado_nao_marca()
    {
        var (c, _, _) = await FuncionarioAsync();
        var r = await Marcar(c, null);
        Assert.Equal("dispositivo_nao_autorizado", Codigo(await r.Content.ReadAsStringAsync()));
        Assert.Equal("dispositivo_nao_autorizado", Codigo(await (await Marcar(c, "token-inventado")).Content.ReadAsStringAsync()));
    }

    [Fact]
    public async Task Marcacao_gera_comprovante_e_aparece_em_hoje_com_o_proximo_tipo()
    {
        var (c, disp, _) = await FuncionarioAsync();
        var comp = await Ler(await Marcar(c, disp));
        Assert.True(comp.GetProperty("nsr").GetInt64() > 0);
        Assert.Equal("Entrada", comp.GetProperty("tipo").GetString());
        Assert.False(comp.GetProperty("foraCerca").GetBoolean());
        Assert.Matches("^[0-9a-f]{8}…[0-9a-f]{4}$", comp.GetProperty("hash").GetString());

        var hoje = await c.GetFromJsonAsync<JsonElement>("/api/v1/marcacoes/hoje");
        Assert.Equal(1, hoje.GetProperty("marcacoes").GetArrayLength());
        Assert.Equal("Saída intervalo", hoje.GetProperty("proximoTipo").GetString());
    }

    [Fact]
    public async Task Duplo_clique_e_recusado_e_reenvio_com_a_mesma_chave_devolve_o_mesmo_registro()
    {
        var (c, disp, _) = await FuncionarioAsync();
        var chave = Guid.NewGuid();
        var primeiro = await Ler(await Marcar(c, disp, chave: chave));
        var reenvio = await Ler(await Marcar(c, disp, chave: chave));
        Assert.Equal(primeiro.GetProperty("nsr").GetInt64(), reenvio.GetProperty("nsr").GetInt64());

        var dupla = await Marcar(c, disp);
        Assert.Equal("marcacao_repetida", Codigo(await dupla.Content.ReadAsStringAsync()));
    }

    [Fact]
    public async Task Fora_da_cerca_registra_mas_sinaliza_com_a_distancia()
    {
        var (c, disp, _) = await FuncionarioAsync();
        var comp = await Ler(await Marcar(c, disp, lat: -23.550520m, lon: -46.633308m)); // Praça da Sé, ~2,4 km
        Assert.True(comp.GetProperty("foraCerca").GetBoolean());
        Assert.InRange(comp.GetProperty("distanciaM").GetInt32(), 2000, 3000);
    }

    [Fact]
    public async Task Dispositivo_revogado_para_de_marcar_na_hora()
    {
        var (c, disp, _) = await FuncionarioAsync();
        var lista = await c.GetFromJsonAsync<JsonElement>("/api/v1/dispositivos");
        var id = lista[0].GetProperty("id").GetGuid();
        Assert.Equal(HttpStatusCode.NoContent, (await c.DeleteAsync($"/api/v1/dispositivos/{id}")).StatusCode);
        Assert.Equal("dispositivo_nao_autorizado", Codigo(await (await Marcar(c, disp)).Content.ReadAsStringAsync()));
    }

    [Fact]
    public async Task Dispositivo_de_outra_pessoa_nao_serve()
    {
        var (_, dispA, _) = await FuncionarioAsync();
        var (outro, _, _) = await FuncionarioAsync();
        Assert.Equal("dispositivo_nao_autorizado", Codigo(await (await Marcar(outro, dispA)).Content.ReadAsStringAsync()));
    }

    [Fact]
    public async Task Cadeia_integra_e_adulteracao_por_fora_e_detectada()
    {
        var (c, disp, colab) = await FuncionarioAsync();
        var nsrs = new List<long>();
        for (var i = 0; i < 3; i++)
        {
            if (i > 0) await Task.Delay(1100);
            nsrs.Add((await Ler(await Marcar(c, disp))).GetProperty("nsr").GetInt64());
        }
        var ok = await Cadeia(colab);
        Assert.True(ok.GetProperty("integra").GetBoolean());
        Assert.Equal(3, ok.GetProperty("total").GetInt32());

        // Um superusuário desliga o trigger e "corrige" a localização da segunda marcação.
        await using (var conn = new NpgsqlConnection(banco.ConnDono))
        {
            await conn.OpenAsync();
            await using var cmd = new NpgsqlCommand("""
                ALTER TABLE ponto.marcacao DISABLE TRIGGER marcacao_imutavel;
                UPDATE ponto.marcacao SET latitude = latitude + 0.01 WHERE colaborador_id = @c AND nsr = @n;
                ALTER TABLE ponto.marcacao ENABLE TRIGGER marcacao_imutavel;
                """, conn);
            cmd.Parameters.AddWithValue("c", colab);
            cmd.Parameters.AddWithValue("n", nsrs[1]);
            await cmd.ExecuteNonQueryAsync();
        }

        var adulterada = await Cadeia(colab);
        Assert.False(adulterada.GetProperty("integra").GetBoolean());
        Assert.Equal(nsrs[1], adulterada.GetProperty("primeiroNsrInvalido").GetInt64());
    }

    [Fact]
    public async Task Banco_recusa_alterar_ou_apagar_marcacao()
    {
        var (c, disp, colab) = await FuncionarioAsync();
        await Ler(await Marcar(c, disp));

        await using var app = await banco.ConexaoAppAsync(banco.EmpresaA);
        foreach (var sql in new[] { "UPDATE ponto.marcacao SET ip = '1.1.1.1' WHERE colaborador_id = @c", "DELETE FROM ponto.marcacao WHERE colaborador_id = @c" })
        {
            await using var cmd = new NpgsqlCommand(sql, app);
            cmd.Parameters.AddWithValue("c", colab);
            var ex = await Assert.ThrowsAsync<PostgresException>(() => cmd.ExecuteNonQueryAsync());
            Assert.Equal(PostgresErrorCodes.InsufficientPrivilege, ex.SqlState);
        }

        // Nem o dono do banco passa pelo trigger.
        await using var dono = new NpgsqlConnection(banco.ConnDono);
        await dono.OpenAsync();
        await using var upd = new NpgsqlCommand("UPDATE ponto.marcacao SET ip = '1.1.1.1' WHERE colaborador_id = @c", dono);
        upd.Parameters.AddWithValue("c", colab);
        var e2 = await Assert.ThrowsAsync<PostgresException>(() => upd.ExecuteNonQueryAsync());
        Assert.Contains("imutáveis", e2.MessageText);
    }

    [Fact]
    public async Task Nsr_e_unico_e_sem_buracos_com_marcacoes_simultaneas()
    {
        var funcionarios = await Task.WhenAll(Enumerable.Range(0, 6).Select(_ => FuncionarioAsync()));
        var respostas = await Task.WhenAll(funcionarios.Select(f => Marcar(f.Cliente, f.Dispositivo)));
        var nsrs = new List<long>();
        foreach (var r in respostas) nsrs.Add((await Ler(r)).GetProperty("nsr").GetInt64());

        Assert.Equal(nsrs.Count, nsrs.Distinct().Count());
        nsrs.Sort();
        Assert.Equal(nsrs.Count - 1, nsrs[^1] - nsrs[0]); // consecutivos: 6 marcações, 6 números seguidos
    }

    [Fact]
    public async Task Outra_empresa_nao_ve_as_marcacoes()
    {
        var (c, disp, colab) = await FuncionarioAsync();
        await Ler(await Marcar(c, disp));
        var hoje = DateOnly.FromDateTime(DateTime.UtcNow);
        var url = $"/api/v1/marcacoes?colaboradorId={colab}&de={hoje.AddDays(-1):yyyy-MM-dd}&ate={hoje.AddDays(1):yyyy-MM-dd}";

        var daA = await (await banco.ClienteDeAsync(BancoFixture.AdminA)).GetFromJsonAsync<JsonElement>(url);
        var daB = await (await banco.ClienteDeAsync(BancoFixture.AdminB)).GetFromJsonAsync<JsonElement>(url);
        Assert.Equal(1, daA.GetArrayLength());
        Assert.Equal(0, daB.GetArrayLength());
    }
}
