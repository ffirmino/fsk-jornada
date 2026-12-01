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
        Assert.Equal(5, j.GetProperty("tabelas").GetProperty("tabelas").GetArrayLength());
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
}
