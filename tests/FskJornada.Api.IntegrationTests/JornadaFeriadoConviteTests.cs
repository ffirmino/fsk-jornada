using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using System.Text.RegularExpressions;
using FskJornada.Api.IntegrationTests.Infra;

namespace FskJornada.Api.IntegrationTests;

[Collection(ColecaoBanco.Nome)]
public sealed class JornadaFeriadoConviteTests(BancoFixture banco)
{
    private static string Codigo(string json) => JsonDocument.Parse(json).RootElement.GetProperty("codigo").GetString()!;

    private static async Task<JsonElement> Ler(HttpResponseMessage r)
    {
        Assert.True(r.IsSuccessStatusCode, await r.Content.ReadAsStringAsync());
        return await r.Content.ReadFromJsonAsync<JsonElement>();
    }

    private static object Dia(string d, string? e, string? sa, string? ra, string? s, bool dsr = false) =>
        new { diaSemana = d, entrada = e, saidaAlmoco = sa, retornoAlmoco = ra, saida = s, dsr };

    private static object JornadaComercial(string nome) => new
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

    [Fact]
    public async Task Jornada_criada_vira_jornada_do_colaborador_e_aparece_com_carga()
    {
        var admin = await banco.ClienteDeAsync(BancoFixture.AdminA);
        var jornada = await Ler(await admin.PostAsJsonAsync("/api/v1/jornadas", JornadaComercial("Comercial A")));
        Assert.Equal(2640, jornada.GetProperty("cargaSemanalMin").GetInt32());
        Assert.Equal(528, jornada.GetProperty("dias")[0].GetProperty("minutosPrevistos").GetInt32());

        var estab = await Ler(await admin.PostAsJsonAsync("/api/v1/estabelecimentos",
            new { nome = "Filial Jornada", tipoDocumento = "Cnpj", documento = "11222333000181" }));
        var colab = await Ler(await admin.PostAsJsonAsync("/api/v1/colaboradores", new
        {
            nome = "Pessoa com Jornada", cpf = "529.982.247-25", estabelecimentoId = estab.GetProperty("id").GetGuid(),
            tipoVinculo = "CLT", dataAdmissao = "2026-02-01", jornadaId = jornada.GetProperty("id").GetGuid(),
        }));
        Assert.Equal("Comercial A", colab.GetProperty("jornada").GetString());

        var lista = await admin.GetFromJsonAsync<JsonElement>("/api/v1/jornadas");
        var item = lista.EnumerateArray().Single(j => j.GetProperty("nome").GetString() == "Comercial A");
        Assert.Equal(1, item.GetProperty("colaboradores").GetInt32());

        var desativar = await admin.PutAsJsonAsync($"/api/v1/jornadas/{jornada.GetProperty("id").GetGuid()}/ativo", new { ativo = false });
        Assert.Equal("jornada_em_uso", Codigo(await desativar.Content.ReadAsStringAsync()));
    }

    [Fact]
    public async Task Jornada_ilegal_volta_422_com_codigo()
    {
        var admin = await banco.ClienteDeAsync(BancoFixture.AdminA);
        var corpo = new
        {
            nome = "Sem almoço",
            dias = new[]
            {
                Dia("Monday", "09:00", null, null, "17:00"), Dia("Tuesday", null, null, null, null), Dia("Wednesday", null, null, null, null),
                Dia("Thursday", null, null, null, null), Dia("Friday", null, null, null, null), Dia("Saturday", null, null, null, null),
                Dia("Sunday", null, null, null, null, dsr: true),
            },
            parametros = new { horaExtraApos = "18:00" },
        };
        var r = await admin.PostAsJsonAsync("/api/v1/jornadas", corpo);
        Assert.Equal(HttpStatusCode.UnprocessableEntity, r.StatusCode);
        Assert.Equal("intervalo_insuficiente", Codigo(await r.Content.ReadAsStringAsync()));
    }

    [Fact]
    public async Task Operador_nao_cria_jornada() =>
        Assert.Equal(HttpStatusCode.Forbidden,
            (await (await banco.ClienteDeAsync(BancoFixture.OperadorA)).PostAsJsonAsync("/api/v1/jornadas", JornadaComercial("x"))).StatusCode);

    [Fact]
    public async Task Feriados_juntam_nacionais_e_os_da_empresa_sem_vazar_para_outra()
    {
        var adminA = await banco.ClienteDeAsync(BancoFixture.AdminA);
        await Ler(await adminA.PostAsJsonAsync("/api/v1/feriados",
            new { data = "2026-07-09", descricao = "Revolução Constitucionalista", abrangencia = "Estadual", recorrente = true }));

        var natalComoEmpresa = await adminA.PostAsJsonAsync("/api/v1/feriados",
            new { data = "2026-12-25", descricao = "Natal", abrangencia = "Empresa", recorrente = false });
        Assert.Equal("feriado_duplicado", Codigo(await natalComoEmpresa.Content.ReadAsStringAsync()));

        var anoA = await adminA.GetFromJsonAsync<JsonElement>("/api/v1/feriados?ano=2027");
        Assert.Contains(anoA.EnumerateArray(), f => f.GetProperty("data").GetString() == "2027-07-09");
        Assert.Contains(anoA.EnumerateArray(), f => f.GetProperty("data").GetString() == "2027-03-26"
                                                     && f.GetProperty("abrangencia").GetString() == "Nacional");

        var anoB = await (await banco.ClienteDeAsync(BancoFixture.AdminB)).GetFromJsonAsync<JsonElement>("/api/v1/feriados?ano=2027");
        Assert.DoesNotContain(anoB.EnumerateArray(), f => f.GetProperty("data").GetString() == "2027-07-09");
    }

    [Fact]
    public async Task Convite_por_email_ate_o_primeiro_login()
    {
        var admin = await banco.ClienteDeAsync(BancoFixture.AdminA);
        var resultado = await Ler(await admin.PostAsJsonAsync("/api/v1/usuarios/convites",
            new { nome = "Nova Pessoa", email = "nova.pessoa@teste.local", perfis = new[] { "Operador" } }));
        Assert.Equal("Convite", resultado.GetProperty("tipo").GetString());
        Assert.True(resultado.GetProperty("emailEnviado").GetBoolean());

        // O link do e-mail é o mesmo devolvido ao Admin.
        var email = banco.Emails.Ultimo("nova.pessoa@teste.local");
        var link = resultado.GetProperty("link").GetString()!;
        Assert.Contains(link, email.Texto);
        Assert.StartsWith("http://portal.teste/convite?token=", link);
        var token = Uri.UnescapeDataString(Regex.Match(link, "token=(.+)$").Groups[1].Value);

        var pendentes = await admin.GetFromJsonAsync<JsonElement>("/api/v1/usuarios/convites");
        Assert.Contains(pendentes.EnumerateArray(), c => c.GetProperty("email").GetString() == "nova.pessoa@teste.local");

        var publico = await Ler(await banco.Anonimo().GetAsync($"/api/v1/convites/{Uri.EscapeDataString(token)}"));
        Assert.Equal("Empresa A Ltda", publico.GetProperty("empresa").GetString());

        var fraca = await banco.Anonimo().PostAsJsonAsync($"/api/v1/convites/{Uri.EscapeDataString(token)}/aceitar", new { senha = "123" });
        Assert.Equal("senha_fraca", Codigo(await fraca.Content.ReadAsStringAsync()));

        var aceite = await Ler(await banco.Anonimo().PostAsJsonAsync($"/api/v1/convites/{Uri.EscapeDataString(token)}/aceitar", new { senha = "MinhaSenha1" }));
        var eu = await banco.ClienteCom(aceite.GetProperty("accessToken").GetString()!).GetFromJsonAsync<JsonElement>("/api/v1/auth/me");
        Assert.Equal("nova.pessoa@teste.local", eu.GetProperty("email").GetString());
        Assert.Equal(banco.EmpresaA, eu.GetProperty("empresaAtiva").GetProperty("id").GetGuid());

        // Uso único.
        var deNovo = await banco.Anonimo().GetAsync($"/api/v1/convites/{Uri.EscapeDataString(token)}");
        Assert.Equal("convite_invalido", Codigo(await deNovo.Content.ReadAsStringAsync()));
    }

    [Fact]
    public async Task Convite_para_quem_ja_tem_conta_libera_acesso_na_hora()
    {
        var adminB = await banco.ClienteDeAsync(BancoFixture.AdminB);
        var r = await Ler(await adminB.PostAsJsonAsync("/api/v1/usuarios/convites",
            new { nome = "Convidável", email = BancoFixture.Convidavel, perfis = new[] { "Operador" } }));
        Assert.Equal("AcessoLiberado", r.GetProperty("tipo").GetString());
        Assert.Contains("Empresa B", banco.Emails.Ultimo(BancoFixture.Convidavel).Assunto);

        var s = await banco.EntrarAsync(BancoFixture.Convidavel);
        Assert.Equal(2, s.Empresas.Count);
    }

    [Fact]
    public async Task Convite_cancelado_ou_reenviado_invalida_o_link_antigo()
    {
        var admin = await banco.ClienteDeAsync(BancoFixture.AdminA);
        var primeiro = await Ler(await admin.PostAsJsonAsync("/api/v1/usuarios/convites",
            new { nome = "Reenvio", email = "reenvio@teste.local", perfis = new[] { "RH" } }));
        var token1 = Regex.Match(primeiro.GetProperty("link").GetString()!, "token=(.+)$").Groups[1].Value;

        var reenviado = await Ler(await admin.PostAsync($"/api/v1/usuarios/convites/{primeiro.GetProperty("conviteId").GetGuid()}/reenviar", null));
        var token2 = Regex.Match(reenviado.GetProperty("link").GetString()!, "token=(.+)$").Groups[1].Value;

        Assert.Equal(HttpStatusCode.UnprocessableEntity, (await banco.Anonimo().GetAsync($"/api/v1/convites/{token1}")).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await banco.Anonimo().GetAsync($"/api/v1/convites/{token2}")).StatusCode);

        await admin.DeleteAsync($"/api/v1/usuarios/convites/{primeiro.GetProperty("conviteId").GetGuid()}");
        Assert.Equal(HttpStatusCode.UnprocessableEntity, (await banco.Anonimo().GetAsync($"/api/v1/convites/{token2}")).StatusCode);
    }
}
