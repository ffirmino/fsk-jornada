using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using FskJornada.Api.IntegrationTests.Infra;

namespace FskJornada.Api.IntegrationTests;

[Collection(ColecaoBanco.Nome)]
public sealed class EspelhoTests(BancoFixture banco)
{
    private static int _seq;

    private sealed record Pessoa(Guid Id, HttpClient Cliente);
    private sealed record Cenario(Pessoa Coordenador, Pessoa Membro, Pessoa MembroSubequipe, Pessoa DeFora, Guid Jornada);

    /// <summary>Equipe X (gestor = Coordenador) com o Membro; subequipe Y (filha de X) com outro membro;
    /// um colaborador de fora sem equipe e sem jornada.</summary>
    private async Task<Cenario> CenarioAsync()
    {
        var admin = await banco.ClienteDeAsync(BancoFixture.AdminA);
        var n = Interlocked.Increment(ref _seq);
        var estab = (await Ler(await admin.PostAsJsonAsync("/api/v1/estabelecimentos", new
        {
            nome = $"Espelho {n}", tipoDocumento = "Cnpj", documento = "11222333000181",
            latitude = -23.564224m, longitude = -46.652857m, raioMetros = 150,
        }))).GetProperty("id").GetGuid();
        var jornada = (await Ler(await admin.PostAsJsonAsync("/api/v1/jornadas", Comercial($"Espelho {n}")))).GetProperty("id").GetGuid();
        var x = (await Ler(await admin.PostAsJsonAsync("/api/v1/equipes", new { nome = $"Equipe X {n}" }))).GetProperty("id").GetGuid();
        var y = (await Ler(await admin.PostAsJsonAsync("/api/v1/equipes", new { nome = $"Equipe Y {n}", equipePaiId = x }))).GetProperty("id").GetGuid();

        async Task<Pessoa> Criar(string nome, string perfil, Guid? equipe, Guid? jornadaId)
        {
            var colab = (await Ler(await admin.PostAsJsonAsync("/api/v1/colaboradores", new
            {
                nome = $"{nome} {n}", cpf = Cpf(), estabelecimentoId = estab, equipeId = equipe,
                tipoVinculo = "CLT", dataAdmissao = "2026-01-05", jornadaId,
            }))).GetProperty("id").GetGuid();
            var email = $"espelho.{nome.ToLowerInvariant()}{n}.{Guid.NewGuid():N}@teste.local";
            await Ler(await admin.PostAsJsonAsync("/api/v1/usuarios", new
            {
                nome = $"{nome} {n}", email, senhaInicial = "Espelho2026", perfis = new[] { perfil }, colaboradorId = colab,
            }));
            var login = await Ler(await banco.Anonimo().PostAsJsonAsync("/api/v1/auth/login", new { email, senha = "Espelho2026" }));
            return new Pessoa(colab, banco.ClienteCom(login.GetProperty("accessToken").GetString()!));
        }

        var coord = await Criar("Coord", "Coordenador", x, jornada);
        var membro = await Criar("Membro", "Operador", x, jornada);
        var sub = await Criar("Sub", "Operador", y, jornada);
        var fora = await Criar("Fora", "Operador", null, null);
        await Ler(await admin.PutAsJsonAsync($"/api/v1/equipes/{x}", new { nome = $"Equipe X {n}", gestorColaboradorId = coord.Id }));
        return new Cenario(coord, membro, sub, fora, jornada);
    }

    [Fact]
    public async Task Meu_espelho_traz_o_mes_inteiro_com_as_marcacoes_de_hoje()
    {
        var c = await CenarioAsync();
        var disp = (await Ler(await c.Membro.Cliente.PostAsJsonAsync("/api/v1/dispositivos", new { nome = "Teste", tipo = "Extensao" })))
            .GetProperty("token").GetString()!;
        await Ler(await Marcar(c.Membro.Cliente, disp));
        await Task.Delay(1100); // intervalo mínimo nos testes = 1 s
        await Ler(await Marcar(c.Membro.Cliente, disp));

        var e = await Ler(await c.Membro.Cliente.GetAsync("/api/v1/espelho"));
        var de = DateOnly.Parse(e.GetProperty("de").GetString()!);
        var ate = DateOnly.Parse(e.GetProperty("ate").GetString()!);
        Assert.Equal(1, de.Day);
        Assert.Equal(ate.Day, e.GetProperty("dias").GetArrayLength());
        Assert.False(e.GetProperty("semJornada").GetBoolean());
        Assert.StartsWith("Membro", e.GetProperty("colaborador").GetProperty("nome").GetString());

        var comMarcacao = e.GetProperty("dias").EnumerateArray().Where(d => d.GetProperty("marcacoes").GetArrayLength() > 0).ToList();
        var hoje = Assert.Single(comMarcacao);
        Assert.Equal(2, hoje.GetProperty("marcacoes").GetArrayLength());
        Assert.True(e.GetProperty("totais").GetProperty("minutosTrabalhados").GetInt32() >= 0);
    }

    [Fact]
    public async Task Coordenador_ve_a_arvore_da_sua_equipe_e_mais_ninguem()
    {
        var c = await CenarioAsync();
        Assert.Equal(HttpStatusCode.OK, (await c.Coordenador.Cliente.GetAsync($"/api/v1/espelho?colaboradorId={c.Membro.Id}")).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await c.Coordenador.Cliente.GetAsync($"/api/v1/espelho?colaboradorId={c.MembroSubequipe.Id}")).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await c.Coordenador.Cliente.GetAsync($"/api/v1/espelho?colaboradorId={c.DeFora.Id}")).StatusCode);

        var hoje = DateOnly.FromDateTime(DateTime.Today);
        Assert.Equal(HttpStatusCode.Forbidden, (await c.Coordenador.Cliente.GetAsync(
            $"/api/v1/marcacoes?colaboradorId={c.DeFora.Id}&de={hoje.AddDays(-5):yyyy-MM-dd}&ate={hoje:yyyy-MM-dd}")).StatusCode);

        var equipe = await Ler(await c.Coordenador.Cliente.GetAsync("/api/v1/espelho/equipe"));
        var ids = equipe.GetProperty("colaboradores").EnumerateArray().Select(x => x.GetProperty("colaboradorId").GetGuid()).ToHashSet();
        Assert.Equal(new HashSet<Guid> { c.Membro.Id, c.MembroSubequipe.Id }, ids);
    }

    [Fact]
    public async Task Operador_so_ve_o_proprio_e_RH_ve_todos()
    {
        var c = await CenarioAsync();
        Assert.Equal(HttpStatusCode.Forbidden, (await c.Membro.Cliente.GetAsync($"/api/v1/espelho?colaboradorId={c.MembroSubequipe.Id}")).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await c.Membro.Cliente.GetAsync("/api/v1/espelho/equipe")).StatusCode);

        var rh = await banco.ClienteDeAsync(BancoFixture.AdminA);
        var fora = await Ler(await rh.GetAsync($"/api/v1/espelho?colaboradorId={c.DeFora.Id}"));
        Assert.True(fora.GetProperty("semJornada").GetBoolean());
        Assert.Equal(0, fora.GetProperty("dias").GetArrayLength());

        var todos = await Ler(await rh.GetAsync("/api/v1/espelho/equipe"));
        var ids = todos.GetProperty("colaboradores").EnumerateArray().Select(x => x.GetProperty("colaboradorId").GetGuid()).ToHashSet();
        Assert.Contains(c.DeFora.Id, ids);
        Assert.Contains(c.Coordenador.Id, ids);
    }

    [Theory]
    [InlineData("2026-13")]
    [InlineData("novembro")]
    [InlineData("2099-01")]
    public async Task Competencia_invalida(string competencia)
    {
        var c = await CenarioAsync();
        var r = await c.Membro.Cliente.GetAsync($"/api/v1/espelho?competencia={competencia}");
        Assert.Equal(HttpStatusCode.UnprocessableEntity, r.StatusCode);
        Assert.Contains("competencia_invalida", await r.Content.ReadAsStringAsync());
    }

    // ---------- Apoio ----------

    private static object Comercial(string nome)
    {
        static object Dia(string d, string? e, string? sa, string? ra, string? s, bool dsr = false) =>
            new { diaSemana = d, entrada = e, saidaAlmoco = sa, retornoAlmoco = ra, saida = s, dsr };
        return new
        {
            nome,
            dias = new[]
            {
                Dia("Monday", "08:00", "12:00", "13:00", "17:48"), Dia("Tuesday", "08:00", "12:00", "13:00", "17:48"),
                Dia("Wednesday", "08:00", "12:00", "13:00", "17:48"), Dia("Thursday", "08:00", "12:00", "13:00", "17:48"),
                Dia("Friday", "08:00", "12:00", "13:00", "17:48"), Dia("Saturday", null, null, null, null),
                Dia("Sunday", null, null, null, null, dsr: true),
            },
            parametros = new { toleranciaMarcacaoMin = 5, toleranciaDiariaMin = 10, modoHoraExtra = "AposHorario", horaExtraApos = "18:00" },
        };
    }

    private static Task<HttpResponseMessage> Marcar(HttpClient c, string dispositivo)
    {
        var req = new HttpRequestMessage(HttpMethod.Post, "/api/v1/marcacoes")
        {
            Content = JsonContent.Create(new { latitude = -23.5643m, longitude = -46.6529m, precisaoM = 20 }),
        };
        req.Headers.Add("X-Dispositivo-Token", dispositivo);
        return c.SendAsync(req);
    }

    private static async Task<JsonElement> Ler(HttpResponseMessage r)
    {
        Assert.True(r.IsSuccessStatusCode, $"{(int)r.StatusCode}: {await r.Content.ReadAsStringAsync()}");
        return await r.Content.ReadFromJsonAsync<JsonElement>();
    }

    private static string Cpf()
    {
        var d = new int[11];
        for (var i = 0; i < 9; i++) d[i] = Random.Shared.Next(10);
        d[0] = 1 + Random.Shared.Next(9);
        for (var t = 9; t < 11; t++)
        {
            var soma = 0;
            for (var i = 0; i < t; i++) soma += d[i] * (t + 1 - i);
            d[t] = soma % 11 < 2 ? 0 : 11 - soma % 11;
        }
        return string.Concat(d);
    }
}
