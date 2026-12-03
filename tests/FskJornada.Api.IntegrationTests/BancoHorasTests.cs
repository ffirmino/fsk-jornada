using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using FskJornada.Api.IntegrationTests.Infra;
using FskJornada.Domain.Ponto;

namespace FskJornada.Api.IntegrationTests;

[Collection(ColecaoBanco.Nome)]
public sealed class BancoHorasTests(BancoFixture banco)
{
    [Fact]
    public async Task Fechamento_leva_o_saldo_ao_banco_e_a_folha_mostra_o_que_pagar()
    {
        var rh = await banco.ClienteDeAsync(BancoFixture.AdminA);
        var hoje = DateOnly.FromDateTime(DateTime.Today);
        var inicioMes = new DateOnly(hoje.Year, hoje.Month, 1).AddMonths(-5);
        var comp = inicioMes.ToString("yyyy-MM");
        var feriados = FeriadosNacionais.Do(inicioMes.Year).Select(f => f.Data).ToHashSet();
        var dia = inicioMes.AddMonths(1).AddDays(-1);
        while (dia.DayOfWeek is DayOfWeek.Saturday or DayOfWeek.Sunday || feriados.Contains(dia)) dia = dia.AddDays(-1);

        // Pessoa admitida no último dia útil do mês, que trabalhou 10h (2h a mais que a jornada).
        var (pessoa, colaboradorId) = await PessoaAsync(rh, dia);
        var motivos = (await Ler(await rh.GetAsync("/api/v1/motivos-ajuste"))).EnumerateArray()
            .ToDictionary(m => m.GetProperty("descricao").GetString()!, m => m.GetProperty("id").GetGuid());
        foreach (var h in new[] { "08:00", "12:00", "13:00", "19:00" })
            await Ler(await rh.PostAsJsonAsync("/api/v1/ajustes", new
            {
                colaboradorId, data = dia, tipo = "Incluir", motivoId = motivos["Esquecimento de marcação"],
                justificativa = "Marcações do teste do banco", dataHora = $"{dia:yyyy-MM-dd}T{h}:00",
            }), HttpStatusCode.Created);

        await Ler(await rh.PutAsJsonAsync("/api/v1/banco-horas/configuracao", new { ativo = true, prazoMeses = 6 }));
        try
        {
            await Erro(rh.PutAsJsonAsync("/api/v1/banco-horas/configuracao", new { ativo = true, prazoMeses = 13 }), "banco_prazo_invalido");

            // Prévia: período aberto, a folha já zera a extra (vai para o banco).
            var previa = await Ler(await rh.GetAsync($"/api/v1/relatorios/folha?competencia={comp}"));
            Assert.Equal("Aberto", previa.GetProperty("status").GetString());
            var lp = Linha(previa, colaboradorId);
            Assert.Equal(600, lp.GetProperty("trabalhado").GetInt32());
            Assert.Equal(0, lp.GetProperty("horaExtra50").GetInt32());
            Assert.Equal(120, lp.GetProperty("bancoCreditoMes").GetInt32());

            await Ler(await rh.PostAsync($"/api/v1/periodos/{comp}/fechar", null));
            try
            {
                var extrato = await Ler(await pessoa.GetAsync("/api/v1/banco-horas"));
                Assert.True(extrato.GetProperty("participa").GetBoolean());
                Assert.Equal(120, extrato.GetProperty("saldo").GetInt32());
                var mov = Assert.Single(extrato.GetProperty("movimentos").EnumerateArray());
                Assert.Equal("Apuracao", mov.GetProperty("tipo").GetString());
                Assert.Equal(dia.AddDays(DateTime.DaysInMonth(dia.Year, dia.Month) - dia.Day).AddMonths(6).ToString("yyyy-MM-dd"),
                    mov.GetProperty("vencimento").GetString());

                // RH paga 1h na folha deste mês; não paga mais do que o saldo.
                var compFolha = hoje.ToString("yyyy-MM");
                var pago = await Ler(await rh.PostAsJsonAsync("/api/v1/banco-horas/lancamentos", new
                    { colaboradorId, tipo = "Pagamento", minutos = 60, competenciaFolha = compFolha, motivo = "Pagamento de 1h em folha" }));
                Assert.Equal(60, pago.GetProperty("saldo").GetInt32());
                await Erro(rh.PostAsJsonAsync("/api/v1/banco-horas/lancamentos", new
                    { colaboradorId, tipo = "Pagamento", minutos = 120, competenciaFolha = compFolha, motivo = "Pagar tudo" }), "saldo_insuficiente");
                Assert.Equal(HttpStatusCode.Forbidden, (await pessoa.PostAsJsonAsync("/api/v1/banco-horas/lancamentos", new
                    { colaboradorId, tipo = "Ajuste", minutos = 600, motivo = "Me dei horas" })).StatusCode);

                // Refechar não duplica a apuração.
                await Ler(await rh.PostAsJsonAsync($"/api/v1/periodos/{comp}/reabrir", new { motivo = "Conferência do banco" }));
                await Ler(await rh.PostAsync($"/api/v1/periodos/{comp}/fechar", null));
                Assert.Equal(2, (await Ler(await pessoa.GetAsync("/api/v1/banco-horas"))).GetProperty("movimentos").GetArrayLength());

                // Folha do mês fechado e da competência do pagamento.
                var folha = await Ler(await rh.GetAsync($"/api/v1/relatorios/folha?competencia={comp}"));
                Assert.Equal("Fechado", folha.GetProperty("status").GetString());
                Assert.Equal("Pendente", Linha(folha, colaboradorId).GetProperty("aceite").GetString());
                var atual = await Ler(await rh.GetAsync($"/api/v1/relatorios/folha?competencia={compFolha}"));
                Assert.Equal(60, Linha(atual, colaboradorId).GetProperty("bancoPagar").GetInt32());
                var csv = await (await rh.GetAsync($"/api/v1/relatorios/folha.csv?competencia={comp}")).Content.ReadAsStringAsync();
                Assert.StartsWith("Competência;Situação do período;Colaborador;CPF", csv.TrimStart('﻿'));
                Assert.Contains("Fechado;Pessoa Banco", csv);

                var painel = await Ler(await rh.GetAsync("/api/v1/banco-horas/painel"));
                Assert.True(painel.GetProperty("ativo").GetBoolean());
                Assert.Contains(painel.GetProperty("pessoas").EnumerateArray(), p => p.GetProperty("colaboradorId").GetGuid() == colaboradorId);
                Assert.Equal(HttpStatusCode.Forbidden, (await pessoa.GetAsync("/api/v1/banco-horas/painel")).StatusCode);
                Assert.Equal(HttpStatusCode.Forbidden, (await pessoa.GetAsync($"/api/v1/relatorios/folha?competencia={comp}")).StatusCode);
                var oc = await Ler(await rh.GetAsync($"/api/v1/relatorios/ocorrencias?competencia={comp}"));
                Assert.Equal(JsonValueKind.Array, oc.GetProperty("itens").ValueKind);
            }
            finally { await rh.PostAsJsonAsync($"/api/v1/periodos/{comp}/reabrir", new { motivo = "Fim do teste do banco" }); }
        }
        finally { await rh.PutAsJsonAsync("/api/v1/banco-horas/configuracao", new { ativo = false, prazoMeses = 6 }); }
    }

    private static JsonElement Linha(JsonElement folha, Guid colaboradorId) =>
        folha.GetProperty("linhas").EnumerateArray().Single(l => l.GetProperty("colaboradorId").GetGuid() == colaboradorId);

    private async Task<(HttpClient, Guid)> PessoaAsync(HttpClient rh, DateOnly admissao)
    {
        var sufixo = Guid.NewGuid().ToString("N")[..8];
        var estab = (await Ler(await rh.PostAsJsonAsync("/api/v1/estabelecimentos", new
        {
            nome = $"Banco {sufixo}", tipoDocumento = "Cnpj", documento = "11222333000181", latitude = -23.564224m, longitude = -46.652857m, raioMetros = 150,
        }))).GetProperty("id").GetGuid();
        static object Dia(string d, string? e, string? sa, string? ra, string? s, bool dsr = false) =>
            new { diaSemana = d, entrada = e, saidaAlmoco = sa, retornoAlmoco = ra, saida = s, dsr };
        var jornada = (await Ler(await rh.PostAsJsonAsync("/api/v1/jornadas", new
        {
            nome = $"Banco {sufixo}",
            dias = new[]
            {
                Dia("Monday", "08:00", "12:00", "13:00", "17:00"), Dia("Tuesday", "08:00", "12:00", "13:00", "17:00"),
                Dia("Wednesday", "08:00", "12:00", "13:00", "17:00"), Dia("Thursday", "08:00", "12:00", "13:00", "17:00"),
                Dia("Friday", "08:00", "12:00", "13:00", "17:00"), Dia("Saturday", null, null, null, null), Dia("Sunday", null, null, null, null, dsr: true),
            },
            parametros = new { toleranciaMarcacaoMin = 5, toleranciaDiariaMin = 10, modoHoraExtra = "AposHorario", horaExtraApos = "17:00" },
        }))).GetProperty("id").GetGuid();
        var colab = (await Ler(await rh.PostAsJsonAsync("/api/v1/colaboradores", new
        {
            nome = $"Pessoa Banco {sufixo}", cpf = Cpf(), estabelecimentoId = estab, tipoVinculo = "CLT", dataAdmissao = admissao, jornadaId = jornada,
        }))).GetProperty("id").GetGuid();
        var email = $"banco.{sufixo}@teste.local";
        await Ler(await rh.PostAsJsonAsync("/api/v1/usuarios", new
            { nome = $"Pessoa Banco {sufixo}", email, senhaInicial = "BancoHoras2026", perfis = new[] { "Operador" }, colaboradorId = colab }));
        var login = await Ler(await banco.Anonimo().PostAsJsonAsync("/api/v1/auth/login", new { email, senha = "BancoHoras2026" }));
        return (banco.ClienteCom(login.GetProperty("accessToken").GetString()!), colab);
    }

    private static async Task Erro(Task<HttpResponseMessage> chamada, string codigo)
    {
        var r = await chamada;
        var corpo = await r.Content.ReadAsStringAsync();
        Assert.True(r.StatusCode == HttpStatusCode.UnprocessableEntity && corpo.Contains(codigo), $"{(int)r.StatusCode}: {corpo}");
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
