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

    private static Task<HttpResponseMessage> MarcarApp(HttpClient c, string dispositivo, object corpo, Guid? chave = null)
    {
        var req = new HttpRequestMessage(HttpMethod.Post, "/api/v1/marcacoes") { Content = JsonContent.Create(corpo) };
        req.Headers.Add("X-Dispositivo-Token", dispositivo);
        if (chave is not null) req.Headers.Add("Idempotency-Key", chave.ToString());
        return c.SendAsync(req);
    }

    [Fact]
    public async Task App_marca_offline_com_a_hora_do_celular_e_guarda_biometria_e_gps()
    {
        var (c, _, colaboradorId) = await FuncionarioAsync();
        var celular = (await Ler(await c.PostAsJsonAsync("/api/v1/dispositivos", new { nome = "Galaxy A55", tipo = "Android" })))
            .GetProperty("token").GetString()!;
        var feitaEm = DateTimeOffset.UtcNow.AddHours(-2).AddMinutes(-7);
        var chave = Guid.NewGuid();
        var corpo = new
        {
            // Como o celular manda: com o fuso local, não em UTC.
            latitude = -23.5643m, longitude = -46.6529m, precisaoM = 12, horaDispositivo = feitaEm.ToOffset(TimeSpan.FromHours(-3)),
            offline = true, biometriaOk = true, autenticador = "biometria_forte", gpsSimulado = true,
        };

        var comp = await Ler(await MarcarApp(c, celular, corpo, chave));
        var fuso = TimeZoneInfo.FindSystemTimeZoneById("America/Sao_Paulo");
        var esperado = TimeZoneInfo.ConvertTimeFromUtc(feitaEm.UtcDateTime, fuso);
        Assert.Equal(esperado.ToString("yyyy-MM-dd HH:mm"), comp.GetProperty("dataHora").GetDateTime().ToString("yyyy-MM-dd HH:mm"));

        // Reenvio da fila (mesma chave) devolve o mesmo comprovante
        var repetido = await Ler(await MarcarApp(c, celular, corpo, chave));
        Assert.Equal(comp.GetProperty("id").GetGuid(), repetido.GetProperty("id").GetGuid());

        var admin = await banco.ClienteDeAsync(BancoFixture.AdminA);
        var dia = DateOnly.FromDateTime(esperado).ToString("yyyy-MM-dd");
        var lista = await admin.GetFromJsonAsync<JsonElement>($"/api/v1/marcacoes?colaboradorId={colaboradorId}&de={dia}&ate={dia}");
        var m = lista.EnumerateArray().Single(x => x.GetProperty("id").GetGuid() == comp.GetProperty("id").GetGuid());
        Assert.True(m.GetProperty("offline").GetBoolean());
        Assert.NotEqual(JsonValueKind.Null, m.GetProperty("recebidaEm").ValueKind);
        Assert.True(m.GetProperty("biometriaOk").GetBoolean());
        Assert.Equal("biometria_forte", m.GetProperty("autenticador").GetString());
        Assert.True(m.GetProperty("gpsSimulado").GetBoolean());
        Assert.True((await Cadeia(colaboradorId)).GetProperty("integra").GetBoolean());

        // Uma marcação online depois continua a cadeia normalmente
        Assert.Equal(HttpStatusCode.OK, (await MarcarApp(c, celular, new { latitude = -23.5643m, longitude = -46.6529m, biometriaOk = false })).StatusCode);
        Assert.True((await Cadeia(colaboradorId)).GetProperty("integra").GetBoolean());
    }

    [Fact]
    public async Task Offline_tem_limites_e_so_vale_no_app()
    {
        var (c, extensao, colaboradorId) = await FuncionarioAsync();
        var celular = (await Ler(await c.PostAsJsonAsync("/api/v1/dispositivos", new { nome = "Moto G", tipo = "Android" })))
            .GetProperty("token").GetString()!;

        async Task<string> Erro(string disp, DateTimeOffset hora)
        {
            var r = await MarcarApp(c, disp, new { horaDispositivo = hora, offline = true });
            Assert.Equal(HttpStatusCode.UnprocessableEntity, r.StatusCode);
            return Codigo(await r.Content.ReadAsStringAsync());
        }

        Assert.Equal("offline_nao_permitido", await Erro(extensao, DateTimeOffset.UtcNow.AddMinutes(-30)));
        Assert.Equal("offline_antiga", await Erro(celular, DateTimeOffset.UtcNow.AddHours(-73)));
        Assert.Equal("offline_hora_futura", await Erro(celular, DateTimeOffset.UtcNow.AddMinutes(10)));
        var semHora = await (await MarcarApp(c, celular, new { offline = true })).Content.ReadAsStringAsync();
        Assert.True(semHora.Contains("offline_sem_hora"), semHora);

        // A extensão não informa biometria: o campo é ignorado
        var comp = await Ler(await MarcarApp(c, extensao, new { latitude = -23.5643m, longitude = -46.6529m, biometriaOk = true, gpsSimulado = true }));
        var admin = await banco.ClienteDeAsync(BancoFixture.AdminA);
        var hoje = comp.GetProperty("dataHora").GetDateTime().ToString("yyyy-MM-dd");
        var m = (await admin.GetFromJsonAsync<JsonElement>($"/api/v1/marcacoes?colaboradorId={colaboradorId}&de={hoje}&ate={hoje}"))
            .EnumerateArray().Single(x => x.GetProperty("id").GetGuid() == comp.GetProperty("id").GetGuid());
        Assert.Equal(JsonValueKind.Null, m.GetProperty("biometriaOk").ValueKind);
        Assert.Equal(JsonValueKind.Null, m.GetProperty("gpsSimulado").ValueKind);

        // Offline num horário que já tem marcação é recusado
        var r2 = await MarcarApp(c, celular, new { horaDispositivo = DateTimeOffset.UtcNow.AddSeconds(-20), offline = true });
        var corpo2 = await r2.Content.ReadAsStringAsync();
        Assert.True(corpo2.Contains("marcacao_repetida"), $"{(int)r2.StatusCode} {corpo2}");
    }

    [Fact]
    public async Task Selfie_obrigatoria_no_app_fica_cifrada_na_cadeia_e_cada_abertura_e_registrada()
    {
        var admin = await banco.ClienteDeAsync(BancoFixture.AdminA);
        var (c, extensao, colaboradorId) = await FuncionarioAsync();
        var celular = (await Ler(await c.PostAsJsonAsync("/api/v1/dispositivos", new { nome = "Galaxy S24", tipo = "Android" })))
            .GetProperty("token").GetString()!;
        var cfg = await Ler(await admin.PutAsJsonAsync("/api/v1/marcacoes/configuracao-selfie", new { modo = "Obrigatoria", retencaoDias = 90 }));
        try
        {
            Assert.True(cfg.GetProperty("disponivel").GetBoolean());
            Assert.Equal("Obrigatoria", (await Ler(await c.GetAsync("/api/v1/marcacoes/hoje"))).GetProperty("selfie").GetString());
            await Assert_Codigo(admin.PutAsJsonAsync("/api/v1/marcacoes/configuracao-selfie", new { modo = "Opcional", retencaoDias = 10 }),
                "selfie_retencao_invalida");

            // Sem selfie o app é recusado; a extensão não tem câmera e segue marcando.
            await Assert_Codigo(MarcarApp(c, celular, new { latitude = -23.5643m, longitude = -46.6529m }), "selfie_obrigatoria");
            await Assert_Codigo(MarcarApp(c, celular, new { selfie = Convert.ToBase64String("não é imagem"u8.ToArray()) }), "selfie_formato");
            await Assert_Codigo(MarcarApp(c, celular, new { selfie = "%%%" }), "selfie_formato");

            var foto = new byte[] { 0xFF, 0xD8, 0xFF, 0xE0, 0, 16, (byte)'J', (byte)'F', (byte)'I', (byte)'F', 0, 1, 2, 3, 0xFF, 0xD9 };
            var comp = await Ler(await MarcarApp(c, celular, new { latitude = -23.5643m, longitude = -46.6529m, selfie = Convert.ToBase64String(foto) }));
            Assert.True(comp.GetProperty("selfie").GetBoolean());
            var id = comp.GetProperty("id").GetGuid();
            Assert.True((await Cadeia(colaboradorId)).GetProperty("integra").GetBoolean());

            // No disco fica cifrado (não começa com o JPEG).
            var pasta = Path.Combine(Path.GetTempPath(), "fsk-anexos-testes");
            var arquivo = Directory.GetFiles(pasta, "*.bin", SearchOption.AllDirectories).OrderByDescending(File.GetLastWriteTimeUtc).First();
            Assert.Equal("FSK1"u8.ToArray(), File.ReadAllBytes(arquivo)[..4]);

            // O próprio e o RH abrem a foto original; outro funcionário não enxerga.
            var minha = await c.GetAsync($"/api/v1/marcacoes/{id}/selfie");
            Assert.Equal("image/jpeg", minha.Content.Headers.ContentType?.MediaType);
            Assert.Equal(foto, await minha.Content.ReadAsByteArrayAsync());
            Assert.Equal(foto, await (await admin.GetAsync($"/api/v1/marcacoes/{id}/selfie")).Content.ReadAsByteArrayAsync());
            var (outro, _, _) = await FuncionarioAsync();
            Assert.Equal(HttpStatusCode.NotFound, (await outro.GetAsync($"/api/v1/marcacoes/{id}/selfie")).StatusCode);

            var hoje = comp.GetProperty("dataHora").GetDateTime().ToString("yyyy-MM-dd");
            var m = (await admin.GetFromJsonAsync<JsonElement>($"/api/v1/marcacoes?colaboradorId={colaboradorId}&de={hoje}&ate={hoje}"))
                .EnumerateArray().Single(x => x.GetProperty("id").GetGuid() == id);
            Assert.True(m.GetProperty("selfie").GetBoolean());

            // A extensão ignora a selfie mesmo se mandar (espera o intervalo mínimo de 1 s dos testes).
            await Task.Delay(1100);
            var semFoto = await Ler(await MarcarApp(c, extensao, new { latitude = -23.5643m, longitude = -46.6529m, selfie = Convert.ToBase64String(foto) }));
            Assert.False(semFoto.GetProperty("selfie").GetBoolean());

            // Cada abertura fica registrada (duas acima).
            await using var conn = new Npgsql.NpgsqlConnection(banco.ConnDono);
            await conn.OpenAsync();
            await using var cmd = new Npgsql.NpgsqlCommand(
                "SELECT count(*) FROM ponto.acesso_selfie a JOIN ponto.selfie_marcacao s ON s.id = a.selfie_id WHERE s.marcacao_id = @m", conn);
            cmd.Parameters.AddWithValue("m", id);
            Assert.Equal(2L, (long)(await cmd.ExecuteScalarAsync())!);
        }
        finally
        {
            await admin.PutAsJsonAsync("/api/v1/marcacoes/configuracao-selfie", new { modo = "Desligada", retencaoDias = 90 });
        }
    }

    private static async Task Assert_Codigo(Task<HttpResponseMessage> chamada, string codigo)
    {
        var r = await chamada;
        var corpo = await r.Content.ReadAsStringAsync();
        Assert.True(r.StatusCode == HttpStatusCode.UnprocessableEntity && corpo.Contains(codigo), $"{(int)r.StatusCode}: {corpo}");
    }
}
