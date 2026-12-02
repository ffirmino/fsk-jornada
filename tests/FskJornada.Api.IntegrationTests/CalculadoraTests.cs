using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using FskJornada.Api.IntegrationTests.Infra;
using Npgsql;

namespace FskJornada.Api.IntegrationTests;

[Collection(ColecaoBanco.Nome)]
public sealed class CalculadoraTests(BancoFixture banco)
{
    [Fact]
    public async Task Simulacao_PJ_usa_as_tabelas_do_banco()
    {
        var cli = await banco.ClienteDeAsync(BancoFixture.OperadorA);
        var r = await cli.PostAsJsonAsync("/api/v1/calculadoras/pj?data=2026-06-01", new { faturamentoMensal = 20000, proLabore = 5600 });
        Assert.Equal(HttpStatusCode.OK, r.StatusCode);
        var j = await r.Content.ReadFromJsonAsync<JsonElement>();
        var c = j.GetProperty("resultado").GetProperty("escolhido");
        Assert.Equal("III", c.GetProperty("anexo").GetString());
        Assert.Equal(1460m, c.GetProperty("das").GetDecimal());
        Assert.Equal(228.86m, c.GetProperty("irrf").GetDecimal());
        Assert.Equal(17695.14m, c.GetProperty("liquidoTotal").GetDecimal());
        Assert.Equal(5600m, j.GetProperty("resultado").GetProperty("ideal").GetProperty("proLabore").GetDecimal());
        Assert.Equal(6, j.GetProperty("tabelas").GetProperty("tabelas").GetArrayLength());
    }

    [Fact]
    public async Task Tabelas_vigentes_e_validacoes()
    {
        var cli = await banco.ClienteDeAsync(BancoFixture.OperadorA);
        var t = await cli.GetFromJsonAsync<JsonElement>("/api/v1/calculadoras/tabelas");
        Assert.Equal(8475.55m, t.GetProperty("valores").GetProperty("inss").GetProperty("teto").GetDecimal());
        Assert.Contains(t.GetProperty("tabelas").EnumerateArray(), x => x.GetProperty("fonte").GetString()!.Contains("15.270"));

        var antes = await cli.GetAsync("/api/v1/calculadoras/tabelas?data=2025-06-01");
        Assert.Equal(HttpStatusCode.UnprocessableEntity, antes.StatusCode);
        Assert.Contains("tabela_ausente", await antes.Content.ReadAsStringAsync());

        var invalido = await cli.PostAsJsonAsync("/api/v1/calculadoras/pj", new { faturamentoMensal = 0 });
        Assert.Equal(HttpStatusCode.UnprocessableEntity, invalido.StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await banco.Anonimo().GetAsync("/api/v1/calculadoras/tabelas")).StatusCode);
    }

    [Fact]
    public async Task Aplicacao_nao_apaga_tabelas_legais()
    {
        await using var conn = await banco.ConexaoAppAsync(banco.EmpresaA);
        await using var cmd = new NpgsqlCommand("DELETE FROM calculo.tabela_legal", conn);
        var ex = await Assert.ThrowsAsync<PostgresException>(() => cmd.ExecuteNonQueryAsync());
        Assert.Equal("42501", ex.SqlState);
    }

    [Fact]
    public async Task CLT_cooperado_e_comparativo_usam_os_parametros_do_banco()
    {
        var cli = await banco.ClienteDeAsync(BancoFixture.OperadorA);

        var clt = await (await cli.PostAsJsonAsync("/api/v1/calculadoras/clt?data=2026-06-01",
            new { salario = 5000, regime = "LucroPresumidoOuReal" })).Content.ReadFromJsonAsync<JsonElement>();
        var res = clt.GetProperty("resultado");
        Assert.Equal(4498.49m, res.GetProperty("mensal").GetProperty("liquido").GetDecimal());
        Assert.Equal(0.278m, res.GetProperty("mensal").GetProperty("aliquotaPatronal").GetDecimal());
        Assert.Equal(90533.33m, res.GetProperty("anual").GetProperty("custoEmpresa").GetDecimal());
        Assert.Contains(clt.GetProperty("tabelas").GetProperty("tabelas").EnumerateArray(), t => t.GetProperty("tipo").GetString() == "ParametrosTrabalho");

        var coop = await (await cli.PostAsJsonAsync("/api/v1/calculadoras/cooperado", new { producao = 10000 })).Content.ReadFromJsonAsync<JsonElement>();
        Assert.Equal(6204.78m, coop.GetProperty("resultado").GetProperty("liquido").GetDecimal());

        var cmp = await (await cli.PostAsJsonAsync("/api/v1/calculadoras/comparativo", new { clt = new { salario = 5000 } })).Content.ReadFromJsonAsync<JsonElement>();
        var colunas = cmp.GetProperty("resultado").GetProperty("colunas").EnumerateArray().ToList();
        Assert.Equal(3, colunas.Count);
        Assert.All(colunas, c => Assert.Equal(72000m, c.GetProperty("custoAnualContratante").GetDecimal()));
        Assert.True(cmp.GetProperty("resultado").GetProperty("pjEquivalente").GetDecimal() > 0);

        var ruim = await cli.PostAsJsonAsync("/api/v1/calculadoras/clt", new { salario = 3000, fap = 5 });
        Assert.Equal(HttpStatusCode.UnprocessableEntity, ruim.StatusCode);
        Assert.Contains("encargos_invalidos", await ruim.Content.ReadAsStringAsync());
    }

    [Fact]
    public async Task Simulacoes_salvas_sao_de_cada_pessoa()
    {
        var dono = await banco.ClienteDeAsync(BancoFixture.OperadorA);
        var salvar = await dono.PostAsJsonAsync("/api/v1/calculadoras/simulacoes",
            new { tipo = "Clt", nome = "Proposta Acme", entrada = new { salario = 7000, regime = "Simples", dependentes = 1 } });
        Assert.Equal(HttpStatusCode.OK, salvar.StatusCode);
        var s = await salvar.Content.ReadFromJsonAsync<JsonElement>();
        var id = s.GetProperty("id").GetGuid();
        Assert.Equal("Simples", s.GetProperty("entrada").GetProperty("regime").GetString());

        var lista = await dono.GetFromJsonAsync<JsonElement>("/api/v1/calculadoras/simulacoes?tipo=Clt");
        Assert.Contains(lista.EnumerateArray(), x => x.GetProperty("id").GetGuid() == id);

        // Outra pessoa da mesma empresa e outra empresa não enxergam nem alteram
        var colega = await banco.ClienteDeAsync(BancoFixture.AdminA);
        Assert.DoesNotContain((await colega.GetFromJsonAsync<JsonElement>("/api/v1/calculadoras/simulacoes")).EnumerateArray(),
            x => x.GetProperty("id").GetGuid() == id);
        Assert.Equal(HttpStatusCode.NotFound, (await colega.DeleteAsync($"/api/v1/calculadoras/simulacoes/{id}")).StatusCode);
        await using (var conn = await banco.ConexaoAppAsync(banco.EmpresaB))
        await using (var cmd = new NpgsqlCommand($"SELECT count(*) FROM calculo.simulacao WHERE id = '{id}'", conn))
            Assert.Equal(0L, await cmd.ExecuteScalarAsync());

        var renomear = await dono.PutAsJsonAsync($"/api/v1/calculadoras/simulacoes/{id}",
            new { tipo = "Clt", nome = "Proposta Acme v2", entrada = new { salario = 7500 } });
        Assert.Equal("Proposta Acme v2", (await renomear.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("nome").GetString());

        var invalida = await dono.PostAsJsonAsync("/api/v1/calculadoras/simulacoes", new { tipo = "Cooperado", nome = "x", entrada = new { producao = -1 } });
        Assert.Equal(HttpStatusCode.UnprocessableEntity, invalida.StatusCode);

        Assert.Equal(HttpStatusCode.NoContent, (await dono.DeleteAsync($"/api/v1/calculadoras/simulacoes/{id}")).StatusCode);
        Assert.DoesNotContain((await dono.GetFromJsonAsync<JsonElement>("/api/v1/calculadoras/simulacoes")).EnumerateArray(),
            x => x.GetProperty("id").GetGuid() == id);
    }
}
