using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using FskJornada.Api.IntegrationTests.Infra;
using FskJornada.Application.Estabelecimentos;
using FskJornada.Domain.Core;
using Npgsql;

namespace FskJornada.Api.IntegrationTests;

[Collection(ColecaoBanco.Nome)]
public sealed class IsolamentoEAuditoriaTests(BancoFixture banco)
{
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web)
    {
        Converters = { new System.Text.Json.Serialization.JsonStringEnumConverter() },
    };

    private async Task<EstabelecimentoDto> CriarNaEmpresaAAsync(string nome)
    {
        var resp = await (await banco.ClienteDeAsync(BancoFixture.AdminA)).PostAsJsonAsync("/api/v1/estabelecimentos",
            new CriarEstabelecimento(nome, TipoDocumentoEstabelecimento.Cnpj, "11.222.333/0001-81",
                Latitude: -23.550520m, Longitude: -46.633308m, RaioMetros: 150), Json);
        Assert.Equal(HttpStatusCode.Created, resp.StatusCode);
        return (await resp.Content.ReadFromJsonAsync<EstabelecimentoDto>(Json))!;
    }

    [Fact]
    public async Task Estabelecimento_de_uma_empresa_nao_aparece_para_outra()
    {
        var criado = await CriarNaEmpresaAAsync("Matriz Paulista");

        var clienteA = await banco.ClienteDeAsync(BancoFixture.AdminA);
        var clienteB = await banco.ClienteDeAsync(BancoFixture.AdminB);
        var daA = await clienteA.GetFromJsonAsync<List<EstabelecimentoDto>>("/api/v1/estabelecimentos", Json);
        var daB = await clienteB.GetFromJsonAsync<List<EstabelecimentoDto>>("/api/v1/estabelecimentos", Json);
        var detalheEmB = await clienteB.GetAsync($"/api/v1/estabelecimentos/{criado.Id}");

        Assert.Contains(daA!, e => e.Id == criado.Id);
        Assert.DoesNotContain(daB!, e => e.Id == criado.Id);
        Assert.Equal(HttpStatusCode.NotFound, detalheEmB.StatusCode);
    }

    [Fact]
    public async Task Sem_token_a_api_recusa_com_401()
    {
        var resp = await banco.Anonimo().PostAsJsonAsync("/api/v1/estabelecimentos",
            new CriarEstabelecimento("Filial", TipoDocumentoEstabelecimento.Cnpj, "11222333000181"), Json);
        Assert.Equal(HttpStatusCode.Unauthorized, resp.StatusCode);
    }

    [Fact]
    public async Task Documento_invalido_retorna_422_com_codigo()
    {
        var resp = await (await banco.ClienteDeAsync(BancoFixture.AdminA)).PostAsJsonAsync("/api/v1/estabelecimentos",
            new CriarEstabelecimento("Filial", TipoDocumentoEstabelecimento.Cnpj, "11.222.333/0001-82"), Json);

        Assert.Equal(HttpStatusCode.UnprocessableEntity, resp.StatusCode);
        Assert.Equal("application/problem+json", resp.Content.Headers.ContentType?.MediaType);
        Assert.Contains("cnpj_invalido", await resp.Content.ReadAsStringAsync());
    }

    [Fact]
    public async Task Rls_bloqueia_leitura_mesmo_sem_o_filtro_do_ef()
    {
        await CriarNaEmpresaAAsync("Filial RLS");
        const string sql = "SELECT count(*) FROM core.estabelecimento WHERE tenant_id = @a";

        async Task<long> ContarComo(Guid? empresa)
        {
            await using var conn = await banco.ConexaoAppAsync(empresa);
            await using var cmd = new NpgsqlCommand(sql, conn);
            cmd.Parameters.AddWithValue("a", banco.EmpresaA);
            return (long)(await cmd.ExecuteScalarAsync())!;
        }

        Assert.True(await ContarComo(banco.EmpresaA) > 0);
        Assert.Equal(0, await ContarComo(banco.EmpresaB));
        Assert.Equal(0, await ContarComo(null));
    }

    [Fact]
    public async Task Rls_bloqueia_gravar_linha_de_outra_empresa()
    {
        await using var conn = await banco.ConexaoAppAsync(banco.EmpresaB);
        await using var cmd = new NpgsqlCommand("""
            INSERT INTO core.estabelecimento (id, tenant_id, nome, tipo_documento, documento, raio_metros, ativo, criado_em)
            VALUES (gen_random_uuid(), @a, 'Invasor', 'Cnpj', '11222333000181', 200, true, now())
            """, conn);
        cmd.Parameters.AddWithValue("a", banco.EmpresaA);

        var ex = await Assert.ThrowsAsync<PostgresException>(() => cmd.ExecuteNonQueryAsync());
        Assert.Equal(PostgresErrorCodes.InsufficientPrivilege, ex.SqlState);
    }

    [Fact]
    public async Task Criacao_fica_registrada_na_auditoria_com_o_depois()
    {
        var criado = await CriarNaEmpresaAAsync("Filial Auditada");

        await using var conn = await banco.ConexaoAppAsync(banco.EmpresaA);
        await using var cmd = new NpgsqlCommand(
            "SELECT acao, depois->>'nome' FROM auditoria.audit_log WHERE entidade = 'Estabelecimento' AND entidade_id = @id", conn);
        cmd.Parameters.AddWithValue("id", criado.Id.ToString());
        await using var r = await cmd.ExecuteReaderAsync();

        Assert.True(await r.ReadAsync());
        Assert.Equal("INSERIR", r.GetString(0));
        Assert.Equal("Filial Auditada", r.GetString(1));
    }

    [Fact]
    public async Task Aplicacao_nao_consegue_apagar_auditoria()
    {
        await using var conn = await banco.ConexaoAppAsync(banco.EmpresaA);
        await using var cmd = new NpgsqlCommand("DELETE FROM auditoria.audit_log", conn);

        var ex = await Assert.ThrowsAsync<PostgresException>(() => cmd.ExecuteNonQueryAsync());
        Assert.Equal(PostgresErrorCodes.InsufficientPrivilege, ex.SqlState);
    }

    [Fact]
    public async Task Health_pronto_confirma_o_banco()
    {
        var resp = await banco.Anonimo().GetAsync("/health/pronto");
        Assert.Equal(HttpStatusCode.OK, resp.StatusCode);
    }
}
