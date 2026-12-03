using System.IO.Compression;
using System.Net;
using System.Net.Http.Json;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using FskJornada.Api.IntegrationTests.Infra;
using FskJornada.Application.Contabilidade;
using FskJornada.Application.Relatorios;
using FskJornada.Domain.Contabilidade;
using FskJornada.Domain.Core;
using FskJornada.Domain.Ponto;

namespace FskJornada.Api.IntegrationTests;

public sealed class ExportadoresFolhaTests
{
    private static LinhaFolha Linha(string? matricula, int he50, int faltasDias, int atrasos) => new(
        Guid.NewGuid(), "Ana", "52998224725", matricula, null, null, TipoVinculo.CLT, 0, 0, he50, 0, 0, faltasDias, 0, atrasos, 0, 0, 0, 0, 0, 0, null);

    private static ConfiguracaoContabilidade Cfg(SistemaFolha s, FormatoHorasFolha f)
    {
        var c = new ConfiguracaoContabilidade("Contábil X", ["dp@contabil.test"]);
        c.Atualizar("Contábil X", ["dp@contabil.test"], s, f, "123",
            new Dictionary<EventoFolha, string> { [EventoFolha.HoraExtra50] = "150", [EventoFolha.FaltasDias] = "40" }, false, 30, true);
        return c;
    }

    [Fact]
    public void Dominio_gera_registro_10_de_48_posicoes_com_horas_e_dias()
    {
        var folha = new FolhaDto("2026-11", new DateOnly(2026, 11, 1), new DateOnly(2026, 11, 30), StatusPeriodo.Fechado, null, false,
            [Linha("77", 150, 2, 30), Linha(null, 60, 0, 0)], Linha(null, 0, 0, 0));
        var a = new ExportadorDominio().Gerar(folha, Cfg(SistemaFolha.Dominio, FormatoHorasFolha.HorasMinutos));
        var linhas = Encoding.Latin1.GetString(a.Conteudo).Split("\r\n", StringSplitOptions.RemoveEmptyEntries);
        Assert.Equal(["10000000007720261100000015011000000230" + "0000000123", "10000000007720261100000004011000000200" + "0000000123"], linhas);
        Assert.All(linhas, l => Assert.Equal(48, l.Length));
        Assert.Equal(2, a.Lancamentos);
        Assert.Contains(a.Avisos, x => x.Contains("sem matrícula"));
        Assert.Contains(a.Avisos, x => x.StartsWith("Atrasos"));
        Assert.Equal(250, ExportadorDominio.ValorHoras(150, FormatoHorasFolha.Decimal));
    }

    [Fact]
    public void Rubrica_do_dominio_so_aceita_digitos()
    {
        var c = new ConfiguracaoContabilidade("X", ["a@b.test"]);
        var e = Assert.Throws<FskJornada.Domain.Comum.DomainException>(() => c.Atualizar("X", ["a@b.test"], SistemaFolha.Dominio,
            FormatoHorasFolha.HorasMinutos, null, new Dictionary<EventoFolha, string> { [EventoFolha.Atrasos] = "HE-1" }, false, 30, true));
        Assert.Equal("rubrica_invalida", e.Codigo);
    }
}

[Collection(ColecaoBanco.Nome)]
public sealed class ContabilidadeTests(BancoFixture banco)
{
    [Fact]
    public async Task Fechamento_envia_o_pacote_e_o_escritorio_baixa_e_confirma()
    {
        var rh = await banco.ClienteDeAsync(BancoFixture.AdminA);
        var hoje = DateOnly.FromDateTime(DateTime.Today);
        var inicioMes = new DateOnly(hoje.Year, hoje.Month, 1).AddMonths(-6);
        var comp = inicioMes.ToString("yyyy-MM");
        var feriados = FeriadosNacionais.Do(inicioMes.Year).Select(f => f.Data).ToHashSet();
        var dia = inicioMes.AddMonths(1).AddDays(-1);
        while (dia.DayOfWeek is DayOfWeek.Saturday or DayOfWeek.Sunday || feriados.Contains(dia)) dia = dia.AddDays(-1);

        var email = $"dp.{Guid.NewGuid():N}@contabil.test";
        // Sem configuração não envia; mês aberto também não.
        var cfg = await Ler(await rh.PutAsJsonAsync("/api/v1/contabilidade/configuracao", new
        {
            escritorio = "Contábil Teste", emails = new[] { email }, sistema = "Dominio", formatoHoras = "HorasMinutos", codigoEmpresa = "123",
            rubricas = new Dictionary<string, string> { ["HoraExtra50"] = "150", ["FaltasDias"] = "40" },
            enviarAoFechar = true, validadeLinkDias = 15, incluirAtestados = true,
        }));
        Assert.Equal("150", cfg.GetProperty("rubricas").GetProperty("HoraExtra50").GetString());
        await Erro(rh.PostAsJsonAsync("/api/v1/contabilidade/envios", new { competencia = hoje.ToString("yyyy-MM") }), "periodo_nao_fechado");

        // Pessoa com matrícula, 10h no último dia útil (2h extras); o fechamento dispara o envio.
        var matricula = Random.Shared.Next(1000, 99999).ToString();
        var colaboradorId = await PessoaAsync(rh, dia, matricula);
        var motivos = (await Ler(await rh.GetAsync("/api/v1/motivos-ajuste"))).EnumerateArray()
            .ToDictionary(m => m.GetProperty("descricao").GetString()!, m => m.GetProperty("id").GetGuid());
        foreach (var h in new[] { "08:00", "12:00", "13:00", "19:00" })
            await Ler(await rh.PostAsJsonAsync("/api/v1/ajustes", new
            {
                colaboradorId, data = dia, tipo = "Incluir", motivoId = motivos["Esquecimento de marcação"],
                justificativa = "Marcações do teste da contabilidade", dataHora = $"{dia:yyyy-MM-dd}T{h}:00",
            }), HttpStatusCode.Created);

        await Ler(await rh.PostAsync($"/api/v1/periodos/{comp}/fechar", null));
        try
        {
            var envio = (await Ler(await rh.GetAsync("/api/v1/contabilidade/envios"))).EnumerateArray()
                .First(e => e.GetProperty("competencia").GetString() == comp);
            Assert.Equal("Enviado", envio.GetProperty("status").GetString());
            Assert.True(envio.GetProperty("automatico").GetBoolean());
            var nomes = envio.GetProperty("arquivos").EnumerateArray().Select(a => a.GetProperty("nome").GetString()!).ToList();
            Assert.Contains($"folha/dominio-lancamentos-{comp}.txt", nomes);
            Assert.Contains($"espelhos/espelhos-{comp}.pdf", nomes);
            Assert.Contains("LEIA-ME.txt", nomes);
            Assert.Contains(nomes, n => n.StartsWith("fiscal/AFD"));
            Assert.Contains(nomes, n => n.StartsWith("fiscal/AEJ"));

            // E-mail com o link; o escritório abre sem login.
            var msg = banco.Emails.Ultimo(email);
            var token = Regex.Match(msg.Texto, @"token=([^\s&]+)").Groups[1].Value;
            var anon = banco.Anonimo();
            var info = await Ler(await anon.GetAsync($"/api/v1/pacotes?token={token}"));
            Assert.Equal(comp, info.GetProperty("competencia").GetString());

            var r = await anon.GetAsync($"/api/v1/pacotes/download?token={token}");
            Assert.Equal(HttpStatusCode.OK, r.StatusCode);
            using (var zip = new ZipArchive(new MemoryStream(await r.Content.ReadAsByteArrayAsync())))
            {
                var dom = zip.GetEntry($"folha/dominio-lancamentos-{comp}.txt")!;
                using var sr = new StreamReader(dom.Open(), Encoding.Latin1);
                var linhas = sr.ReadToEnd().Split("\r\n", StringSplitOptions.RemoveEmptyEntries);
                Assert.Contains($"10{matricula.PadLeft(10, '0')}{comp.Replace("-", "")}00000015011000000200" + "0000000123", linhas);
                var pdf = zip.GetEntry($"espelhos/espelhos-{comp}.pdf")!;
                using var ps = new StreamReader(pdf.Open(), Encoding.Latin1);
                var conteudo = ps.ReadToEnd();
                Assert.StartsWith("%PDF-", conteudo);
                Assert.Contains("/ByteRange", conteudo);
            }

            var conf = await Ler(await anon.PostAsJsonAsync("/api/v1/pacotes/confirmar", new { token, nome = "Maria do DP" }));
            Assert.Equal("Maria do DP", conf.GetProperty("confirmadoPor").GetString());

            var depois = (await Ler(await rh.GetAsync("/api/v1/contabilidade/envios"))).EnumerateArray()
                .First(e => e.GetProperty("id").GetGuid() == envio.GetProperty("id").GetGuid());
            Assert.Equal(1, depois.GetProperty("downloads").GetInt32());
            Assert.Equal("Maria do DP", depois.GetProperty("confirmadoPor").GetString());
            var id = envio.GetProperty("id").GetGuid();
            Assert.Single((await Ler(await rh.GetAsync($"/api/v1/contabilidade/envios/{id}/downloads"))).EnumerateArray());

            // Reenviar troca o link: o antigo para de valer.
            var novo = await Ler(await rh.PostAsync($"/api/v1/contabilidade/envios/{id}/reenviar", null));
            Assert.Contains("/pacote?token=", novo.GetProperty("link").GetString());
            await Erro(anon.GetAsync($"/api/v1/pacotes?token={token}"), "link_invalido");
            var token2 = Regex.Match(novo.GetProperty("link").GetString()!, @"token=([^\s&]+)").Groups[1].Value;
            await Ler(await anon.GetAsync($"/api/v1/pacotes?token={token2}"));

            // Revogado: ninguém mais baixa.
            await Ler(await rh.PostAsync($"/api/v1/contabilidade/envios/{id}/revogar", null));
            await Erro(anon.GetAsync($"/api/v1/pacotes/download?token={token2}"), "link_invalido");

            // O RH continua baixando o próprio pacote.
            Assert.Equal(HttpStatusCode.OK, (await rh.GetAsync($"/api/v1/contabilidade/envios/{id}/pacote")).StatusCode);
        }
        finally
        {
            await rh.PostAsJsonAsync($"/api/v1/periodos/{comp}/reabrir", new { motivo = "Fim do teste da contabilidade" });
            await rh.PutAsJsonAsync("/api/v1/contabilidade/configuracao", new
            {
                escritorio = "Contábil Teste", emails = new[] { email }, sistema = "Generico", formatoHoras = "HorasMinutos",
                enviarAoFechar = false, validadeLinkDias = 30, incluirAtestados = true,
            });
        }
    }

    private async Task<Guid> PessoaAsync(HttpClient rh, DateOnly admissao, string matricula)
    {
        var sufixo = Guid.NewGuid().ToString("N")[..8];
        var estab = (await Ler(await rh.PostAsJsonAsync("/api/v1/estabelecimentos", new
        {
            nome = $"Contab {sufixo}", tipoDocumento = "Cnpj", documento = "11222333000181", latitude = -23.564224m, longitude = -46.652857m, raioMetros = 150,
        }))).GetProperty("id").GetGuid();
        static object Dia(string d, string? e, string? sa, string? ra, string? s, bool dsr = false) =>
            new { diaSemana = d, entrada = e, saidaAlmoco = sa, retornoAlmoco = ra, saida = s, dsr };
        var jornada = (await Ler(await rh.PostAsJsonAsync("/api/v1/jornadas", new
        {
            nome = $"Contab {sufixo}",
            dias = new[]
            {
                Dia("Monday", "08:00", "12:00", "13:00", "17:00"), Dia("Tuesday", "08:00", "12:00", "13:00", "17:00"),
                Dia("Wednesday", "08:00", "12:00", "13:00", "17:00"), Dia("Thursday", "08:00", "12:00", "13:00", "17:00"),
                Dia("Friday", "08:00", "12:00", "13:00", "17:00"), Dia("Saturday", null, null, null, null), Dia("Sunday", null, null, null, null, dsr: true),
            },
            parametros = new { toleranciaMarcacaoMin = 5, toleranciaDiariaMin = 10, modoHoraExtra = "AposHorario", horaExtraApos = "17:00" },
        }))).GetProperty("id").GetGuid();
        return (await Ler(await rh.PostAsJsonAsync("/api/v1/colaboradores", new
        {
            nome = $"Pessoa Contab {sufixo}", cpf = Cpf(), matricula, estabelecimentoId = estab, tipoVinculo = "CLT", dataAdmissao = admissao, jornadaId = jornada,
        }))).GetProperty("id").GetGuid();
    }

    private static async Task<JsonElement> Ler(HttpResponseMessage r, HttpStatusCode? esperado = null)
    {
        Assert.True(esperado is null ? r.IsSuccessStatusCode : r.StatusCode == esperado, $"{(int)r.StatusCode}: {await r.Content.ReadAsStringAsync()}");
        return await r.Content.ReadFromJsonAsync<JsonElement>();
    }

    private static async Task Erro(Task<HttpResponseMessage> t, string codigo)
    {
        var r = await t;
        var corpo = await r.Content.ReadAsStringAsync();
        Assert.False(r.IsSuccessStatusCode, corpo);
        Assert.Equal(codigo, JsonDocument.Parse(corpo).RootElement.GetProperty("codigo").GetString());
    }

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
}
