using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using FskJornada.Api.IntegrationTests.Infra;
using FskJornada.Domain.Ponto;

namespace FskJornada.Api.IntegrationTests;

[Collection(ColecaoBanco.Nome)]
public sealed class TimesheetTests(BancoFixture banco)
{
    private static int _seq;

    [Fact]
    public async Task Horas_por_projeto_conciliadas_com_o_espelho_e_travadas_no_fechamento()
    {
        var rh = await banco.ClienteDeAsync(BancoFixture.AdminA);
        var n = Interlocked.Increment(ref _seq);
        var (pessoa, colaboradorId) = await PessoaAsync(rh, n);
        var dia = DiaUtilPassado();
        var comp = dia.ToString("yyyy-MM");

        // Cadastro: cliente e dois projetos (um não faturável). Operador não cadastra.
        var cliente = await Ler(await rh.PostAsJsonAsync("/api/v1/clientes", new { nome = $"Cliente TS {n} {Guid.NewGuid():N}"[..28], documento = "11.222.333/0001-81" }), HttpStatusCode.Created);
        Assert.Equal("11222333000181", cliente.GetProperty("documento").GetString());
        var clienteId = cliente.GetProperty("id").GetGuid();
        var portal = (await Ler(await rh.PostAsJsonAsync("/api/v1/projetos", new { clienteId, nome = "Portal do cliente", codigo = "OS-1001", faturavel = true }), HttpStatusCode.Created)).GetProperty("id").GetGuid();
        var interno = (await Ler(await rh.PostAsJsonAsync("/api/v1/projetos", new { clienteId, nome = "Reuniões internas", faturavel = false }), HttpStatusCode.Created)).GetProperty("id").GetGuid();
        await Erro(rh.PostAsJsonAsync("/api/v1/projetos", new { clienteId, nome = "portal do CLIENTE", faturavel = true }), "projeto_duplicado");
        Assert.Equal(HttpStatusCode.Forbidden, (await pessoa.PostAsJsonAsync("/api/v1/clientes", new { nome = "X" })).StatusCode);
        Assert.Contains((await Ler(await pessoa.GetAsync("/api/v1/projetos"))).EnumerateArray(), p => p.GetProperty("id").GetGuid() == portal);

        // Trabalhou 8h no dia (RH inclui as marcações já homologadas).
        var motivos = (await Ler(await rh.GetAsync("/api/v1/motivos-ajuste"))).EnumerateArray()
            .ToDictionary(m => m.GetProperty("descricao").GetString()!, m => m.GetProperty("id").GetGuid());
        foreach (var h in new[] { "08:00", "12:00", "13:00", "17:00" })
            await Ler(await rh.PostAsJsonAsync("/api/v1/ajustes", new
            {
                colaboradorId, data = dia, tipo = "Incluir", motivoId = motivos["Esquecimento de marcação"],
                justificativa = "Marcações do teste", dataHora = $"{dia:yyyy-MM-dd}T{h}:00",
            }), HttpStatusCode.Created);

        // Lança 6h no projeto e 1h30 de reunião: falta lançar 30 min.
        var l1 = await Ler(await pessoa.PostAsJsonAsync("/api/v1/timesheet/lancamentos", new
            { projetoId = portal, data = dia, minutos = 360, narrativa = "Tela de pedidos e integração com o ERP" }), HttpStatusCode.Created);
        Assert.True(l1.GetProperty("faturavel").GetBoolean());
        await Ler(await pessoa.PostAsJsonAsync("/api/v1/timesheet/lancamentos", new
            { projetoId = interno, data = dia, minutos = 90, narrativa = "Planejamento da sprint com o time" }), HttpStatusCode.Created);
        await Erro(pessoa.PostAsJsonAsync("/api/v1/timesheet/lancamentos", new { projetoId = portal, data = dia, minutos = 30, narrativa = "curta" }), "narrativa_curta");
        await Erro(pessoa.PostAsJsonAsync("/api/v1/timesheet/lancamentos", new
            { projetoId = portal, data = DateOnly.FromDateTime(DateTime.Today).AddDays(2), minutos = 30, narrativa = "Trabalho no futuro?" }), "data_futura");
        await Erro(pessoa.PostAsJsonAsync("/api/v1/timesheet/lancamentos", new
            { projetoId = portal, data = dia, minutos = 23 * 60, narrativa = "Dia que não acaba nunca" }), "dia_acima_24h");

        var mes = await Ler(await pessoa.GetAsync($"/api/v1/timesheet?competencia={comp}"));
        var d = mes.GetProperty("dias").EnumerateArray().Single(x => x.GetProperty("data").GetString() == dia.ToString("yyyy-MM-dd"));
        Assert.Equal(480, d.GetProperty("trabalhado").GetInt32());
        Assert.Equal(450, d.GetProperty("lancado").GetInt32());
        Assert.Equal("FaltaLancar", d.GetProperty("situacao").GetString());
        Assert.Equal(360, mes.GetProperty("faturavel").GetInt32());

        // Ajusta o lançamento para 6h30: dia conciliado. Editar o de outra pessoa não acha.
        var id = l1.GetProperty("id").GetGuid();
        var alterado = await Ler(await pessoa.PutAsJsonAsync($"/api/v1/timesheet/lancamentos/{id}", new
            { projetoId = portal, data = dia, minutos = 390, narrativa = "Tela de pedidos e integração com o ERP" }));
        Assert.NotEqual(JsonValueKind.Null, alterado.GetProperty("alteradoEm").ValueKind);
        Assert.False((await rh.PutAsJsonAsync($"/api/v1/timesheet/lancamentos/{id}", new
            { projetoId = portal, data = dia, minutos = 10, narrativa = "RH não mexe no dos outros" })).IsSuccessStatusCode);
        d = (await Ler(await pessoa.GetAsync($"/api/v1/timesheet?competencia={comp}"))).GetProperty("dias").EnumerateArray()
            .Single(x => x.GetProperty("data").GetString() == dia.ToString("yyyy-MM-dd"));
        Assert.Equal("Conciliado", d.GetProperty("situacao").GetString());

        // Copiar o dia para o seguinte (sem trabalho): fica "acima do trabalhado".
        var outro = dia.AddDays(1);
        var copiados = await Ler(await pessoa.PostAsJsonAsync("/api/v1/timesheet/copiar-dia", new { de = dia, para = outro }));
        Assert.Equal(2, copiados.GetArrayLength());
        await Erro(pessoa.PostAsJsonAsync("/api/v1/timesheet/copiar-dia", new { de = dia, para = outro }), "dia_com_lancamentos");

        // RH vê o mês da pessoa (só leitura) e o relatório por projeto; CSV abre no Excel.
        var visto = await Ler(await rh.GetAsync($"/api/v1/timesheet?competencia={comp}&colaboradorId={colaboradorId}"));
        Assert.False(visto.GetProperty("proprio").GetBoolean());
        Assert.True(visto.GetProperty("dias").EnumerateArray().SelectMany(x => x.GetProperty("lancamentos").EnumerateArray())
            .All(l => !l.GetProperty("podeEditar").GetBoolean()));
        var rel = await Ler(await rh.GetAsync($"/api/v1/timesheet/relatorio?competencia={comp}&clienteId={clienteId}"));
        var p = rel.GetProperty("projetos").EnumerateArray().Single(x => x.GetProperty("projetoId").GetGuid() == portal);
        Assert.Equal(780, p.GetProperty("minutos").GetInt32());
        Assert.Equal(780, p.GetProperty("minutosFaturaveis").GetInt32());
        Assert.Single(p.GetProperty("pessoas").EnumerateArray());
        var pessoaRel = rel.GetProperty("pessoas").EnumerateArray().Single(x => x.GetProperty("colaboradorId").GetGuid() == colaboradorId);
        Assert.Equal(1, pessoaRel.GetProperty("diasAcima").GetInt32());
        var csv = await rh.GetAsync($"/api/v1/timesheet/relatorio.csv?competencia={comp}&clienteId={clienteId}");
        var texto = await csv.Content.ReadAsStringAsync();
        Assert.StartsWith("Data;Colaborador;Cliente;Projeto", texto.TrimStart('﻿'));
        Assert.Contains("6:30;6,50;Sim;Tela de pedidos", texto);
        Assert.Equal(HttpStatusCode.Forbidden, (await pessoa.GetAsync($"/api/v1/timesheet/relatorio?competencia={comp}")).StatusCode);

        // Projeto inativo não recebe lançamento novo.
        await Ler(await rh.PutAsJsonAsync($"/api/v1/projetos/{interno}", new { clienteId, nome = "Reuniões internas", faturavel = false, ativo = false }));
        await Erro(pessoa.PostAsJsonAsync("/api/v1/timesheet/lancamentos", new
            { projetoId = interno, data = dia.AddDays(-1), minutos = 60, narrativa = "Reunião depois de inativar" }), "projeto_inativo");

        // Período fechado: trava lançar, alterar e excluir.
        var fechar = await rh.PostAsync($"/api/v1/periodos/{comp}/fechar", null);
        if (fechar.IsSuccessStatusCode)
        {
            try
            {
                await Erro(pessoa.DeleteAsync($"/api/v1/timesheet/lancamentos/{id}"), "periodo_fechado");
                await Erro(pessoa.PostAsJsonAsync("/api/v1/timesheet/lancamentos", new
                    { projetoId = portal, data = dia, minutos = 10, narrativa = "Depois do fechamento" }), "periodo_fechado");
                Assert.True((await Ler(await pessoa.GetAsync($"/api/v1/timesheet?competencia={comp}"))).GetProperty("periodoFechado").GetBoolean());
            }
            finally { await rh.PostAsJsonAsync($"/api/v1/periodos/{comp}/reabrir", new { motivo = "Fim do teste do timesheet" }); }
        }
        Assert.Equal(HttpStatusCode.NoContent, (await pessoa.DeleteAsync($"/api/v1/timesheet/lancamentos/{id}")).StatusCode);
    }

    // ---------- Apoio ----------

    private async Task<(HttpClient Cliente, Guid ColaboradorId)> PessoaAsync(HttpClient rh, int n)
    {
        var estab = (await Ler(await rh.PostAsJsonAsync("/api/v1/estabelecimentos", new
        {
            nome = $"TS {n} {Guid.NewGuid():N}"[..20], tipoDocumento = "Cnpj", documento = "11222333000181",
            latitude = -23.564224m, longitude = -46.652857m, raioMetros = 150,
        }))).GetProperty("id").GetGuid();
        var jornada = (await Ler(await rh.PostAsJsonAsync("/api/v1/jornadas", Comercial($"TS {n} {Guid.NewGuid():N}"[..20])))).GetProperty("id").GetGuid();
        var colab = (await Ler(await rh.PostAsJsonAsync("/api/v1/colaboradores", new
        {
            nome = $"Pessoa Timesheet {n}", cpf = Cpf(), estabelecimentoId = estab, tipoVinculo = "CLT", dataAdmissao = "2026-01-05", jornadaId = jornada,
        }))).GetProperty("id").GetGuid();
        var email = $"ts{n}.{Guid.NewGuid():N}@teste.local";
        await Ler(await rh.PostAsJsonAsync("/api/v1/usuarios", new
            { nome = $"Pessoa Timesheet {n}", email, senhaInicial = "Timesheet2026", perfis = new[] { "Operador" }, colaboradorId = colab }));
        var login = await Ler(await banco.Anonimo().PostAsJsonAsync("/api/v1/auth/login", new { email, senha = "Timesheet2026" }));
        return (banco.ClienteCom(login.GetProperty("accessToken").GetString()!), colab);
    }

    /// <summary>Segunda-feira do mês passado (a terça também é útil): dia 10 em diante, sem feriado.</summary>
    private static DateOnly DiaUtilPassado()
    {
        var hoje = DateOnly.FromDateTime(DateTime.Today);
        var d = new DateOnly(hoje.Year, hoje.Month, 1).AddMonths(-1).AddDays(9);
        var feriados = FeriadosNacionais.Do(d.Year).Select(f => f.Data).ToHashSet();
        while (d.DayOfWeek != DayOfWeek.Monday || feriados.Contains(d) || feriados.Contains(d.AddDays(1))) d = d.AddDays(1);
        return d;
    }

    private static async Task Erro(Task<HttpResponseMessage> chamada, string codigo)
    {
        var r = await chamada;
        var corpo = await r.Content.ReadAsStringAsync();
        Assert.True(r.StatusCode == HttpStatusCode.UnprocessableEntity && corpo.Contains(codigo), $"{(int)r.StatusCode}: {corpo}");
    }

    private static object Comercial(string nome)
    {
        static object Dia(string d, string? e, string? sa, string? ra, string? s, bool dsr = false) =>
            new { diaSemana = d, entrada = e, saidaAlmoco = sa, retornoAlmoco = ra, saida = s, dsr };
        return new
        {
            nome,
            dias = new[]
            {
                Dia("Monday", "08:00", "12:00", "13:00", "17:00"), Dia("Tuesday", "08:00", "12:00", "13:00", "17:00"),
                Dia("Wednesday", "08:00", "12:00", "13:00", "17:00"), Dia("Thursday", "08:00", "12:00", "13:00", "17:00"),
                Dia("Friday", "08:00", "12:00", "13:00", "17:00"), Dia("Saturday", null, null, null, null),
                Dia("Sunday", null, null, null, null, dsr: true),
            },
            parametros = new { toleranciaMarcacaoMin = 5, toleranciaDiariaMin = 10, modoHoraExtra = "AposHorario", horaExtraApos = "17:00" },
        };
    }

    private static async Task<JsonElement> Ler(HttpResponseMessage r, HttpStatusCode? esperado = null)
    {
        Assert.True(r.IsSuccessStatusCode, $"{(int)r.StatusCode}: {await r.Content.ReadAsStringAsync()}");
        if (esperado is { } e) Assert.Equal(e, r.StatusCode);
        return r.Content.Headers.ContentLength == 0 ? default : await r.Content.ReadFromJsonAsync<JsonElement>();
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
