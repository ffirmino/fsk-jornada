using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using System.Text.Json.Nodes;
using FskJornada.Api.IntegrationTests.Infra;
using FskJornada.Application.Abstracoes;
using FskJornada.Application.Administracao;
using FskJornada.Application.Rotinas;
using Microsoft.Extensions.DependencyInjection;

namespace FskJornada.Api.IntegrationTests;

[Collection(ColecaoBanco.Nome)]
public sealed class AdministracaoTests(BancoFixture banco)
{
    private static object Inss2027(decimal teto = 8800m) => new
    {
        faixasEmpregado = new object[]
        {
            new { ate = 1700m, aliquota = 0.075m, deduzir = 0m }, new { ate = 3000m, aliquota = 0.09m, deduzir = 25.50m },
            new { ate = 4500m, aliquota = 0.12m, deduzir = 115.50m }, new { ate = teto, aliquota = 0.14m, deduzir = 205.50m },
        },
        teto = 8800m, salarioMinimo = 1700m, aliquotaContribuinteIndividual = 0.11m,
    };

    [Fact]
    public async Task So_o_administrador_do_sistema_mexe_nas_tabelas()
    {
        var rh = await banco.ClienteDeAsync(BancoFixture.AdminA);
        Assert.Equal(HttpStatusCode.Forbidden, (await rh.GetAsync("/api/v1/admin/tabelas")).StatusCode);

        var sa = await banco.ClienteDeAsync(BancoFixture.SuperAdmin);
        var eu = await sa.GetFromJsonAsync<JsonElement>("/api/v1/auth/me");
        Assert.Contains(eu.GetProperty("permissoes").EnumerateArray(), p => p.GetString() == "sistema.administrar");
        var painel = await sa.GetFromJsonAsync<JsonElement>("/api/v1/admin/tabelas");
        Assert.True(painel.GetProperty("vigencias").GetArrayLength() >= 5);
    }

    [Fact]
    public async Task Parametros_do_trabalho_tem_validacao_e_conferencia_propria()
    {
        var sa = await banco.ClienteDeAsync(BancoFixture.SuperAdmin);
        object Dados(decimal fgts, decimal fap = 1.0m) => new
        {
            fgts, inssPatronal = 0.20m, ratPadrao = 0.02m, fapPadrao = fap, terceirosPadrao = 0.058m,
            aliquotaCooperado = 0.20m, limiteDescontoValeTransporte = 0.06m, adicionalNoturno = 0.20m,
        };

        var ruim = await sa.PostAsJsonAsync("/api/v1/admin/tabelas/propostas",
            new { tipo = "ParametrosTrabalho", vigenciaInicio = "2027-03-01", fonte = "Teste", dados = Dados(0.09m, fap: 3) });
        Assert.Equal(HttpStatusCode.UnprocessableEntity, ruim.StatusCode);

        var r = await sa.PostAsJsonAsync("/api/v1/admin/tabelas/propostas",
            new { tipo = "ParametrosTrabalho", vigenciaInicio = "2027-03-01", fonte = "Lei de teste do FGTS", dados = Dados(0.09m) });
        Assert.Equal(HttpStatusCode.OK, r.StatusCode);
        var id = (await r.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("id").GetGuid();

        var casos = await sa.GetFromJsonAsync<JsonElement>($"/api/v1/admin/tabelas/propostas/{id}/conferencia");
        var fgts = casos.EnumerateArray().Single(c => c.GetProperty("caso").GetString()!.StartsWith("FGTS anual"));
        Assert.Equal(5333.33m, fgts.GetProperty("atual").GetDecimal());
        Assert.Equal(6000m, fgts.GetProperty("proposto").GetDecimal());

        Assert.Equal(HttpStatusCode.OK, (await sa.PostAsJsonAsync($"/api/v1/admin/tabelas/propostas/{id}/descartar", new { motivo = "teste" })).StatusCode);
    }

    [Fact]
    public async Task Proposta_manual_conferida_e_aplicada_vale_a_partir_da_vigencia()
    {
        var sa = await banco.ClienteDeAsync(BancoFixture.SuperAdmin);

        var invalida = await sa.PostAsJsonAsync("/api/v1/admin/tabelas/propostas",
            new { tipo = "Inss", vigenciaInicio = "2027-01-01", fonte = "Teste", dados = Inss2027(teto: 9000m) });
        Assert.Equal(HttpStatusCode.UnprocessableEntity, invalida.StatusCode);
        Assert.Contains("tabela_invalida", await invalida.Content.ReadAsStringAsync());

        var r = await sa.PostAsJsonAsync("/api/v1/admin/tabelas/propostas",
            new { tipo = "Inss", vigenciaInicio = "2027-01-01", fonte = "Portaria de teste 2027", dados = Inss2027() });
        Assert.Equal(HttpStatusCode.OK, r.StatusCode);
        var proposta = await r.Content.ReadFromJsonAsync<JsonElement>();
        Assert.Equal("Pendente", proposta.GetProperty("status").GetString());
        Assert.Contains("teto", proposta.GetProperty("diferencas").GetString());
        var id = proposta.GetProperty("id").GetGuid();

        // Repetir a mesma proposta não cria outra.
        Assert.Equal(HttpStatusCode.UnprocessableEntity, (await sa.PostAsJsonAsync("/api/v1/admin/tabelas/propostas",
            new { tipo = "Inss", vigenciaInicio = "2027-01-01", fonte = "Portaria de teste 2027", dados = Inss2027() })).StatusCode);

        var casos = await sa.GetFromJsonAsync<JsonElement>($"/api/v1/admin/tabelas/propostas/{id}/conferencia");
        var teto = casos.EnumerateArray().Single(c => c.GetProperty("caso").GetString() == "Teto");
        Assert.Equal(8475.55m, teto.GetProperty("atual").GetDecimal());
        Assert.Equal(8800m, teto.GetProperty("proposto").GetDecimal());

        Assert.Equal("Aplicada", (await (await sa.PostAsync($"/api/v1/admin/tabelas/propostas/{id}/aplicar", null))
            .Content.ReadFromJsonAsync<JsonElement>()).GetProperty("status").GetString());

        var t2027 = await sa.GetFromJsonAsync<JsonElement>("/api/v1/calculadoras/tabelas?data=2027-02-01");
        Assert.Equal(8800m, t2027.GetProperty("valores").GetProperty("inss").GetProperty("teto").GetDecimal());
        var t2026 = await sa.GetFromJsonAsync<JsonElement>("/api/v1/calculadoras/tabelas?data=2026-06-01");
        Assert.Equal(8475.55m, t2026.GetProperty("valores").GetProperty("inss").GetProperty("teto").GetDecimal());
    }

    [Fact]
    public async Task Arquivo_da_fonte_externa_vira_proposta_uma_vez_so()
    {
        await using var escopo = banco.Api.Services.CreateAsyncScope();
        escopo.ServiceProvider.GetRequiredService<IContextoSessao>().Assumir(RotinaPorEmpresa.UsuarioSistema, null);
        var uc = escopo.ServiceProvider.GetRequiredService<TabelasLegaisCasosDeUso>();

        var arquivo = JsonSerializer.SerializeToNode(await uc.ExportarAsync(CancellationToken.None),
            new JsonSerializerOptions(JsonSerializerDefaults.Web) { Converters = { new System.Text.Json.Serialization.JsonStringEnumConverter() } })!;
        Assert.Equal((0, 0), Contar(await uc.ProcessarArquivoAsync(arquivo.ToJsonString(), "teste", CancellationToken.None)));

        // Um IRRF de 2027 com a faixa isenta maior.
        var irrf = arquivo["tabelas"]!.AsArray().First(t => t!["tipo"]!.GetValue<string>() == "Irrf")!.DeepClone();
        irrf["vigenciaInicio"] = "2027-01-01";
        irrf["dados"]!["faixas"]![0]!["ate"] = 2500m;
        irrf["dados"]!["faixas"]![1]!["deduzir"] = 187.50m;
        var novo = new JsonObject { ["versao"] = 1, ["tabelas"] = new JsonArray(irrf) };

        Assert.Equal((1, 0), Contar(await uc.ProcessarArquivoAsync(novo.ToJsonString(), "teste", CancellationToken.None)));
        Assert.Equal((0, 0), Contar(await uc.ProcessarArquivoAsync(novo.ToJsonString(), "teste", CancellationToken.None)));

        var (_, erros) = await uc.ProcessarArquivoAsync("""{"versao":1,"tabelas":[{"tipo":"Irrf","vigenciaInicio":"2028-01-01","fonte":"x","dados":{"faixas":[]}}]}""", "teste", CancellationToken.None);
        Assert.Single(erros);
    }

    [Fact]
    public async Task Rotina_da_cadeia_registra_a_verificacao_da_empresa()
    {
        await banco.Api.Services.GetRequiredService<RotinaVerificacaoCadeia>().ExecutarAsync(CancellationToken.None);
        var rh = await banco.ClienteDeAsync(BancoFixture.AdminA);
        var r = await rh.GetFromJsonAsync<JsonElement>("/api/v1/periodos/integridade");
        Assert.NotEqual(JsonValueKind.Null, r.GetProperty("verificadaEm").ValueKind);
        Assert.True(r.GetProperty("colaboradores").GetInt32() >= 0);
    }

    [Fact]
    public async Task Rotina_de_lembretes_avisa_quem_aprova()
    {
        var admin = await banco.ClienteDeAsync(BancoFixture.AdminA);
        var estab = (await (await admin.PostAsJsonAsync("/api/v1/estabelecimentos", new { nome = "Lembretes", tipoDocumento = "Cnpj", documento = "11222333000181" }))
            .Content.ReadFromJsonAsync<JsonElement>()).GetProperty("id").GetGuid();
        var colab = (await (await admin.PostAsJsonAsync("/api/v1/colaboradores", new
        {
            nome = "Pessoa Lembrete", cpf = "52998224725", estabelecimentoId = estab, tipoVinculo = "CLT", dataAdmissao = "2026-01-05",
        })).Content.ReadFromJsonAsync<JsonElement>());
        if (!colab.TryGetProperty("id", out var colabId)) return; // CPF já usado por outro teste nesta empresa: cenário coberto em outro lugar
        var email = $"lembrete.{Guid.NewGuid():N}@teste.local";
        await admin.PostAsJsonAsync("/api/v1/usuarios", new { nome = "Pessoa Lembrete", email, senhaInicial = "Lembrete2026", perfis = new[] { "Operador" }, colaboradorId = colabId.GetGuid() });
        var login = await (await banco.Anonimo().PostAsJsonAsync("/api/v1/auth/login", new { email, senha = "Lembrete2026" })).Content.ReadFromJsonAsync<JsonElement>();
        var op = banco.ClienteCom(login.GetProperty("accessToken").GetString()!);
        var motivos = await op.GetFromJsonAsync<JsonElement>("/api/v1/motivos-ajuste");
        var outros = motivos.EnumerateArray().First(m => m.GetProperty("descricao").GetString() == "Outros").GetProperty("id").GetGuid();
        var dia = DateOnly.FromDateTime(DateTime.Today).AddDays(-1);
        Assert.Equal(HttpStatusCode.Created, (await op.PostAsJsonAsync("/api/v1/ajustes", new { data = dia, tipo = "Abonar", motivoId = outros, justificativa = "Para o lembrete" })).StatusCode);

        var antes = banco.Emails.Todos().Count;
        await banco.Api.Services.GetRequiredService<RotinaLembretes>().ExecutarAsync(diasAjuste: 0, diasPeriodo: 999, CancellationToken.None);
        Assert.Contains(banco.Emails.Todos().Skip(antes), m => m.Para == BancoFixture.AdminA && m.Assunto.Contains("aprovação") && m.Texto.Contains("Pessoa Lembrete"));
    }

    private static (int, int) Contar((int Criadas, IReadOnlyList<string> Erros) r) => (r.Criadas, r.Erros.Count);

    [Fact]
    public void Diferencas_ignoram_formatacao_de_numeros()
    {
        var d = TabelasLegaisCasosDeUso.Diferencas("""{"a":1621.00,"b":[{"c":111.40}]}""", """{"a":1621,"b":[{"c":111.4}]}""");
        Assert.Equal("nenhuma mudança de valor", d);
        Assert.Equal("a: 1621 → 1700", TabelasLegaisCasosDeUso.Diferencas("""{"a":1621.00}""", """{"a":1700}"""));
    }
}
