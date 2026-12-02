using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using FskJornada.Api.IntegrationTests.Infra;
using FskJornada.Domain.Ponto;

namespace FskJornada.Api.IntegrationTests;

[Collection(ColecaoBanco.Nome)]
public sealed class AtestadoAceiteTests(BancoFixture banco)
{
    private static int _seq;
    private static readonly byte[] Pdf = "%PDF-1.4\n% atestado de teste\n"u8.ToArray();

    private sealed record Pessoa(Guid Id, string Nome, string Email, HttpClient Cliente);

    [Fact]
    public async Task Atestado_lido_pela_ia_e_aceito_pelo_rh_vira_abono_com_o_arquivo()
    {
        var rh = await banco.ClienteDeAsync(BancoFixture.AdminA);
        var (membro, coord) = await PessoasAsync(rh);
        var dia = DiaUtilPassado();
        var comp = dia.ToString("yyyy-MM");

        var cfg = await Ler(await rh.PutAsJsonAsync("/api/v1/atestados/configuracao", new { validarComIa = true }));
        Assert.True(cfg.GetProperty("validarComIa").GetBoolean());
        Assert.Equal("modelo-de-teste", cfg.GetProperty("modelo").GetString());

        banco.Extrator.Responder(new ExtracaoAtestado(true, true, membro.Nome.ToUpperInvariant(), dia, dia, dia, 1, null, null,
            "Dra. Ana Souza", "123456", "SP", true, true, [], null));
        var enviado = await Ler(await Enviar(membro.Cliente, "Afastamento", dia, dia, Pdf, "atestado.pdf", crm: "123456"), HttpStatusCode.Created);
        var id = enviado.GetProperty("id").GetGuid();
        Assert.Equal("Pendente", enviado.GetProperty("status").GetString());
        // O colaborador não vê a leitura da IA; o RH vê.
        Assert.Equal(JsonValueKind.Null, enviado.GetProperty("analise").ValueKind);
        var paraRh = await Ler(await rh.GetAsync($"/api/v1/atestados/{id}"));
        Assert.Equal("Consistente", paraRh.GetProperty("resultadoIa").GetString());
        Assert.Equal("Confere com o pedido.", paraRh.GetProperty("analise").GetProperty("resumo").GetString());
        Assert.Contains(banco.Emails.Todos(), m => m.Para == BancoFixture.AdminA && m.Assunto.StartsWith("Atestado recebido"));

        // Mesmo arquivo de novo: recusado. Coordenador não enxerga atestado (dado de saúde); o próprio não decide.
        await Erro(Enviar(membro.Cliente, "Afastamento", dia, dia, Pdf, "de-novo.pdf"), HttpStatusCode.UnprocessableEntity, "atestado_duplicado");
        await Erro(coord.Cliente.GetAsync("/api/v1/atestados?caixa=Pendentes"), HttpStatusCode.Forbidden, "sem_permissao");
        await Erro(coord.Cliente.GetAsync($"/api/v1/atestados/{id}"), HttpStatusCode.NotFound, "nao_encontrado");
        Assert.Equal(HttpStatusCode.Forbidden, (await membro.Cliente.PostAsJsonAsync($"/api/v1/atestados/{id}/aceitar", new { })).StatusCode);

        var pendentes = await Ler(await rh.GetAsync("/api/v1/atestados?caixa=Pendentes"));
        Assert.True(Assert.Single(pendentes.EnumerateArray(), a => a.GetProperty("id").GetGuid() == id).GetProperty("podeDecidir").GetBoolean());
        var arquivo = await rh.GetAsync($"/api/v1/atestados/{id}/arquivo");
        Assert.Equal("application/pdf", arquivo.Content.Headers.ContentType?.MediaType);

        Assert.Equal("Falta", await SituacaoAsync(membro.Cliente, comp, dia));
        var aceito = await Ler(await rh.PostAsJsonAsync($"/api/v1/atestados/{id}/aceitar", new { comentario = "Ok" }));
        Assert.Equal("Aceito", aceito.GetProperty("status").GetString());
        Assert.Equal("Atestado aceito", banco.Emails.Ultimo(membro.Email).Assunto);
        Assert.Equal("Abonado", await SituacaoAsync(membro.Cliente, comp, dia));

        // O abono nasce homologado, com o motivo padrão e o mesmo arquivo anexado.
        var ajustes = await Ler(await membro.Cliente.GetAsync("/api/v1/ajustes?caixa=Meus"));
        var abono = Assert.Single(ajustes.EnumerateArray(), a => a.GetProperty("data").GetString() == dia.ToString("yyyy-MM-dd"));
        Assert.Equal("Homologado", abono.GetProperty("status").GetString());
        Assert.Equal(AtestadoMotivo, abono.GetProperty("motivo").GetString());
        Assert.Equal("atestado.pdf", abono.GetProperty("anexo").GetProperty("nome").GetString());

        await Erro(rh.PostAsJsonAsync($"/api/v1/atestados/{id}/recusar", new { comentario = "Tarde" }),
            HttpStatusCode.UnprocessableEntity, "atestado_status_invalido");
    }

    private const string AtestadoMotivo = "Atestado médico";

    [Fact]
    public async Task Divergencia_da_ia_vira_alerta_e_rh_recusa_com_motivo()
    {
        var rh = await banco.ClienteDeAsync(BancoFixture.AdminA);
        await Ler(await rh.PutAsJsonAsync("/api/v1/atestados/configuracao", new { validarComIa = true }));
        var (membro, _) = await PessoasAsync(rh);
        var dia = DiaUtilPassado(5);

        await Erro(Enviar(membro.Cliente, "Afastamento", dia, dia, "nao sou pdf"u8.ToArray(), "x.txt"),
            HttpStatusCode.UnprocessableEntity, "anexo_tipo");

        // Documento de outra pessoa, 1 dia, pedido de 2 dias.
        banco.Extrator.Responder(new ExtracaoAtestado(true, true, "Fulano Beltrano", dia, dia, null, 1, null, null,
            "Dr. X", "99887", "SP", true, true, ["rasura no número de dias"], null));
        var enviado = await Ler(await Enviar(membro.Cliente, "Afastamento", dia, dia.AddDays(1), Pdf.Append((byte)7).ToArray(), "a.pdf"), HttpStatusCode.Created);
        var r = await Ler(await rh.GetAsync($"/api/v1/atestados/{enviado.GetProperty("id").GetGuid()}"));
        Assert.Equal("Divergente", r.GetProperty("resultadoIa").GetString());
        var codigos = r.GetProperty("analise").GetProperty("alertas").EnumerateArray().Select(a => a.GetProperty("codigo").GetString()).ToList();
        Assert.Contains("paciente_diferente", codigos);
        Assert.Contains("dias_a_mais", codigos);
        Assert.Contains("adulteracao", codigos);
        var id = r.GetProperty("id").GetGuid();

        await Erro(rh.PostAsJsonAsync($"/api/v1/atestados/{id}/recusar", new { comentario = "" }), HttpStatusCode.UnprocessableEntity, "campo_obrigatorio");
        var recusado = await Ler(await rh.PostAsJsonAsync($"/api/v1/atestados/{id}/recusar", new { comentario = "Documento não é seu" }));
        Assert.Equal("Recusado", recusado.GetProperty("status").GetString());
        Assert.Equal("Atestado recusado", banco.Emails.Ultimo(membro.Email).Assunto);

        // IA fora do ar: o envio passa e fica "Indisponível"; o RH pode pedir nova leitura.
        banco.Extrator.Falhar();
        var semIa = await Ler(await Enviar(membro.Cliente, "Comparecimento", dia.AddDays(-1), dia.AddDays(-1), Pdf.Append((byte)9).ToArray(),
            "decl.pdf", horaInicio: "09:00", horaFim: "11:00"), HttpStatusCode.Created);
        Assert.Equal("Indisponivel", (await Ler(await rh.GetAsync($"/api/v1/atestados/{semIa.GetProperty("id").GetGuid()}"))).GetProperty("resultadoIa").GetString());
        banco.Extrator.Responder(new ExtracaoAtestado(true, true, membro.Nome, dia.AddDays(-1), dia.AddDays(-1), null, null,
            new TimeOnly(8, 50), new TimeOnly(11, 0), "Dr. Y", "54321", "SP", true, true, [], null));
        var reavaliado = await Ler(await rh.PostAsync($"/api/v1/atestados/{semIa.GetProperty("id").GetGuid()}/reavaliar", null));
        Assert.Equal("Consistente", reavaliado.GetProperty("resultadoIa").GetString());

        // Quem enviou cancela enquanto pendente.
        var cancelado = await Ler(await membro.Cliente.PostAsync($"/api/v1/atestados/{semIa.GetProperty("id").GetGuid()}/cancelar", null));
        Assert.Equal("Cancelado", cancelado.GetProperty("status").GetString());
    }

    [Fact]
    public async Task Sem_ia_ligada_o_atestado_nao_e_lido()
    {
        var rh = await banco.ClienteDeAsync(BancoFixture.AdminB);
        var (membro, _) = await PessoasAsync(rh);
        var cfg = await Ler(await rh.GetAsync("/api/v1/atestados/configuracao"));
        Assert.False(cfg.GetProperty("validarComIa").GetBoolean());
        var antes = banco.Extrator.Chamadas;
        var r = await Ler(await Enviar(membro.Cliente, "Afastamento", DiaUtilPassado(8), DiaUtilPassado(8), Pdf.Append((byte)3).ToArray(), "b.pdf"),
            HttpStatusCode.Created);
        Assert.Equal("NaoAvaliado", r.GetProperty("resultadoIa").GetString());
        Assert.Equal(antes, banco.Extrator.Chamadas);
    }

    [Fact]
    public async Task Fechamento_pede_aceite_e_contestacao_avisa_o_rh()
    {
        // Empresa A: a B é usada pelo teste que muda o dia de início (só pode enquanto nada foi fechado).
        var rh = await banco.ClienteDeAsync(BancoFixture.AdminA);
        var (membro, _) = await PessoasAsync(rh);
        var hoje = DateOnly.FromDateTime(DateTime.Today);
        var comp = new DateOnly(hoje.Year, hoje.Month, 1).AddMonths(-4).ToString("yyyy-MM");

        Assert.Equal(HttpStatusCode.NoContent, (await membro.Cliente.GetAsync($"/api/v1/aceites/{comp}")).StatusCode);
        await Erro(membro.Cliente.PostAsJsonAsync($"/api/v1/aceites/{comp}", new { situacao = "Aceito" }),
            HttpStatusCode.UnprocessableEntity, "periodo_nao_fechado");

        await Ler(await rh.PostAsync($"/api/v1/periodos/{comp}/fechar", null));
        try
        {
            Assert.Contains("aceite", banco.Emails.Ultimo(membro.Email).Assunto);
            var pend = await Ler(await membro.Cliente.GetAsync("/api/v1/aceites/pendentes"));
            var item = Assert.Single(pend.EnumerateArray(), p => p.GetProperty("competencia").GetString() == comp);
            Assert.Equal(64, item.GetProperty("hashEspelho").GetString()!.Length);
            Assert.True(item.GetProperty("podeResponder").GetBoolean());

            await Erro(membro.Cliente.PostAsJsonAsync($"/api/v1/aceites/{comp}", new { situacao = "Contestado", motivo = "" }),
                HttpStatusCode.UnprocessableEntity, "campo_obrigatorio");
            var contestado = await Ler(await membro.Cliente.PostAsJsonAsync($"/api/v1/aceites/{comp}",
                new { situacao = "Contestado", motivo = "Faltou a hora extra do dia 10", origem = "android" }));
            Assert.Equal("Contestado", contestado.GetProperty("situacao").GetString());
            Assert.Equal("Android", contestado.GetProperty("origem").GetString());
            Assert.Contains(banco.Emails.Todos(), m => m.Para == BancoFixture.AdminA && m.Assunto.Contains("contestou"));

            var doPeriodo = await Ler(await rh.GetAsync($"/api/v1/periodos/{comp}/aceites"));
            Assert.True(doPeriodo.GetProperty("contestados").GetInt32() >= 1);
            var linha = Assert.Single(doPeriodo.GetProperty("itens").EnumerateArray(), i => i.GetProperty("colaboradorId").GetGuid() == membro.Id);
            Assert.Equal("Faltou a hora extra do dia 10", linha.GetProperty("motivo").GetString());

            // RH explicou: agora aceita. Aceite é definitivo.
            var aceito = await Ler(await membro.Cliente.PostAsJsonAsync($"/api/v1/aceites/{comp}", new { situacao = "Aceito" }));
            Assert.Equal("Aceito", aceito.GetProperty("situacao").GetString());
            Assert.False(aceito.GetProperty("podeResponder").GetBoolean());
            await Erro(membro.Cliente.PostAsJsonAsync($"/api/v1/aceites/{comp}", new { situacao = "Contestado", motivo = "Mudei de ideia" }),
                HttpStatusCode.UnprocessableEntity, "aceite_ja_dado");
            var pend2 = await Ler(await membro.Cliente.GetAsync("/api/v1/aceites/pendentes"));
            Assert.DoesNotContain(pend2.EnumerateArray(), p => p.GetProperty("competencia").GetString() == comp);

            // Reaberto e fechado de novo: é outra foto, pede novo aceite.
            await Ler(await rh.PostAsJsonAsync($"/api/v1/periodos/{comp}/reabrir", new { motivo = "Correção da hora extra" }));
            await Ler(await rh.PostAsync($"/api/v1/periodos/{comp}/fechar", null));
            var pend3 = await Ler(await membro.Cliente.GetAsync("/api/v1/aceites/pendentes"));
            var novo = Assert.Single(pend3.EnumerateArray(), p => p.GetProperty("competencia").GetString() == comp);
            Assert.Equal(2, novo.GetProperty("numeroFechamento").GetInt32());
            Assert.Equal(JsonValueKind.Null, novo.GetProperty("situacao").ValueKind);
        }
        finally
        {
            await rh.PostAsJsonAsync($"/api/v1/periodos/{comp}/reabrir", new { motivo = "Fim do teste" });
        }
    }

    // ---------- Apoio ----------

    private async Task<(Pessoa Membro, Pessoa Coordenador)> PessoasAsync(HttpClient rh)
    {
        var n = Interlocked.Increment(ref _seq);
        var estab = (await Ler(await rh.PostAsJsonAsync("/api/v1/estabelecimentos", new
        {
            nome = $"Atestados {n} {Guid.NewGuid():N}"[..30], tipoDocumento = "Cnpj", documento = "11222333000181",
            latitude = -23.564224m, longitude = -46.652857m, raioMetros = 150,
        }))).GetProperty("id").GetGuid();
        var jornada = (await Ler(await rh.PostAsJsonAsync("/api/v1/jornadas", Comercial($"Atest {n} {Guid.NewGuid():N}"[..20])))).GetProperty("id").GetGuid();
        var equipe = (await Ler(await rh.PostAsJsonAsync("/api/v1/equipes", new { nome = $"Equipe atest {n} {Guid.NewGuid():N}"[..30] }))).GetProperty("id").GetGuid();

        async Task<Pessoa> Criar(string nome, string perfil)
        {
            var completo = $"{nome} Teste{n}";
            var colab = (await Ler(await rh.PostAsJsonAsync("/api/v1/colaboradores", new
            {
                nome = completo, cpf = Cpf(), estabelecimentoId = estab, equipeId = equipe, tipoVinculo = "CLT",
                dataAdmissao = "2026-01-05", jornadaId = jornada,
            }))).GetProperty("id").GetGuid();
            var email = $"atest.{nome.ToLowerInvariant()}{n}.{Guid.NewGuid():N}@teste.local";
            await Ler(await rh.PostAsJsonAsync("/api/v1/usuarios", new
            {
                nome = completo, email, senhaInicial = "Atestado2026", perfis = new[] { perfil }, colaboradorId = colab,
            }));
            var login = await Ler(await banco.Anonimo().PostAsJsonAsync("/api/v1/auth/login", new { email, senha = "Atestado2026" }));
            return new Pessoa(colab, completo, email, banco.ClienteCom(login.GetProperty("accessToken").GetString()!));
        }

        var coord = await Criar("Coordenadora", "Coordenador");
        var membro = await Criar("Marina", "Operador");
        await Ler(await rh.PutAsJsonAsync($"/api/v1/equipes/{equipe}", new { nome = $"Equipe atest {n}", gestorColaboradorId = coord.Id }));
        return (membro, coord);
    }

    private static Task<HttpResponseMessage> Enviar(HttpClient cli, string tipo, DateOnly inicio, DateOnly fim, byte[] bytes, string nome,
                                                    string? crm = null, string? horaInicio = null, string? horaFim = null)
    {
        var form = new MultipartFormDataContent
        {
            { new StringContent(tipo), "tipo" },
            { new StringContent(inicio.ToString("yyyy-MM-dd")), "inicio" },
            { new StringContent(fim.ToString("yyyy-MM-dd")), "fim" },
            { new ByteArrayContent(bytes), "arquivo", nome },
        };
        if (crm is not null) form.Add(new StringContent(crm), "crm");
        if (horaInicio is not null) form.Add(new StringContent(horaInicio), "horaInicio");
        if (horaFim is not null) form.Add(new StringContent(horaFim), "horaFim");
        return cli.PostAsync("/api/v1/atestados", form);
    }

    /// <summary>Um dia útil do mês passado (sempre encerrado), sem feriado nacional.</summary>
    private static DateOnly DiaUtilPassado(int deslocamento = 0)
    {
        var hoje = DateOnly.FromDateTime(DateTime.Today);
        var d = new DateOnly(hoje.Year, hoje.Month, 1).AddMonths(-1).AddDays(10 + deslocamento);
        var feriados = FeriadosNacionais.Do(d.Year).Select(f => f.Data).ToHashSet();
        while (d.DayOfWeek is DayOfWeek.Saturday or DayOfWeek.Sunday || feriados.Contains(d)) d = d.AddDays(1);
        return d;
    }

    private static async Task<string> SituacaoAsync(HttpClient cli, string comp, DateOnly dia)
    {
        var e = await Ler(await cli.GetAsync($"/api/v1/espelho?competencia={comp}"));
        return e.GetProperty("dias").EnumerateArray().Single(d => d.GetProperty("data").GetString() == dia.ToString("yyyy-MM-dd"))
            .GetProperty("situacao").GetString()!;
    }

    private static async Task Erro(Task<HttpResponseMessage> chamada, HttpStatusCode status, string codigo)
    {
        var r = await chamada;
        var corpo = await r.Content.ReadAsStringAsync();
        Assert.True(r.StatusCode == status, $"Esperava {status}, veio {(int)r.StatusCode}: {corpo}");
        Assert.Contains(codigo, corpo);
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
                Dia("Monday", "08:00", "12:00", "13:00", "17:48"), Dia("Tuesday", "08:00", "12:00", "13:00", "17:48"),
                Dia("Wednesday", "08:00", "12:00", "13:00", "17:48"), Dia("Thursday", "08:00", "12:00", "13:00", "17:48"),
                Dia("Friday", "08:00", "12:00", "13:00", "17:48"), Dia("Saturday", null, null, null, null),
                Dia("Sunday", null, null, null, null, dsr: true),
            },
            parametros = new { toleranciaMarcacaoMin = 5, toleranciaDiariaMin = 10, modoHoraExtra = "AposHorario", horaExtraApos = "18:00" },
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
