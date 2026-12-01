using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using FskJornada.Api.IntegrationTests.Infra;
using FskJornada.Domain.Ponto;
using Npgsql;

namespace FskJornada.Api.IntegrationTests;

[Collection(ColecaoBanco.Nome)]
public sealed class AjusteTests(BancoFixture banco)
{
    private static int _seq;

    private sealed record Pessoa(Guid Id, string Email, HttpClient Cliente);
    private sealed record Cenario(HttpClient Rh, Pessoa Coordenador, Pessoa Membro, Pessoa DeFora, Dictionary<string, Guid> Motivos);

    /// <summary>Um dia útil do mês passado (sempre encerrado), sem feriado nacional.</summary>
    private static DateOnly DiaUtilPassado(int deslocamento = 0)
    {
        var hoje = DateOnly.FromDateTime(DateTime.Today);
        var d = new DateOnly(hoje.Year, hoje.Month, 1).AddMonths(-1).AddDays(3 + deslocamento);
        var feriados = FeriadosNacionais.Do(d.Year).Select(f => f.Data).ToHashSet();
        while (d.DayOfWeek is DayOfWeek.Saturday or DayOfWeek.Sunday || feriados.Contains(d)) d = d.AddDays(1);
        return d;
    }

    private async Task<Cenario> CenarioAsync(string admin)
    {
        var rh = await banco.ClienteDeAsync(admin);
        var n = Interlocked.Increment(ref _seq);
        var estab = (await Ler(await rh.PostAsJsonAsync("/api/v1/estabelecimentos", new
        {
            nome = $"Ajustes {n}", tipoDocumento = "Cnpj", documento = "11222333000181",
            latitude = -23.564224m, longitude = -46.652857m, raioMetros = 150,
        }))).GetProperty("id").GetGuid();
        var jornada = (await Ler(await rh.PostAsJsonAsync("/api/v1/jornadas", Comercial($"Ajustes {n}")))).GetProperty("id").GetGuid();
        var equipe = (await Ler(await rh.PostAsJsonAsync("/api/v1/equipes", new { nome = $"Equipe ajustes {n}" }))).GetProperty("id").GetGuid();

        async Task<Pessoa> Criar(string nome, string perfil, Guid? eq)
        {
            var colab = (await Ler(await rh.PostAsJsonAsync("/api/v1/colaboradores", new
            {
                nome = $"{nome} {n}", cpf = Cpf(), estabelecimentoId = estab, equipeId = eq, tipoVinculo = "CLT",
                dataAdmissao = "2026-01-05", jornadaId = jornada,
            }))).GetProperty("id").GetGuid();
            var email = $"ajuste.{nome.ToLowerInvariant()}{n}.{Guid.NewGuid():N}@teste.local";
            await Ler(await rh.PostAsJsonAsync("/api/v1/usuarios", new
            {
                nome = $"{nome} {n}", email, senhaInicial = "Ajuste2026", perfis = new[] { perfil }, colaboradorId = colab,
            }));
            var login = await Ler(await banco.Anonimo().PostAsJsonAsync("/api/v1/auth/login", new { email, senha = "Ajuste2026" }));
            return new Pessoa(colab, email, banco.ClienteCom(login.GetProperty("accessToken").GetString()!));
        }

        var coord = await Criar("Coord", "Coordenador", equipe);
        var membro = await Criar("Membro", "Operador", equipe);
        var fora = await Criar("Fora", "Operador", null);
        await Ler(await rh.PutAsJsonAsync($"/api/v1/equipes/{equipe}", new { nome = $"Equipe ajustes {n}", gestorColaboradorId = coord.Id }));

        var motivos = (await Ler(await membro.Cliente.GetAsync("/api/v1/motivos-ajuste"))).EnumerateArray()
            .ToDictionary(m => m.GetProperty("descricao").GetString()!, m => m.GetProperty("id").GetGuid());
        return new Cenario(rh, coord, membro, fora, motivos);
    }

    [Fact]
    public async Task Abono_pedido_aprovado_e_homologado_entra_no_espelho()
    {
        var c = await CenarioAsync(BancoFixture.AdminA);
        var dia = DiaUtilPassado();
        var comp = dia.ToString("yyyy-MM");

        Assert.Equal("Falta", await SituacaoAsync(c.Membro.Cliente, comp, dia));

        var aj = await Ler(await c.Membro.Cliente.PostAsJsonAsync("/api/v1/ajustes", new
        {
            data = dia, tipo = "Abonar", motivoId = c.Motivos["Folga concedida pela empresa"], justificativa = "Folga combinada com o gestor",
        }), HttpStatusCode.Created);
        var id = aj.GetProperty("id").GetGuid();
        Assert.Equal("PendenteGestor", aj.GetProperty("status").GetString());
        Assert.Contains("para aprovar", banco.Emails.Ultimo(c.Coordenador.Email).Assunto);

        // Pendente aparece no espelho mas ainda não conta.
        var esp = await Ler(await c.Membro.Cliente.GetAsync($"/api/v1/espelho?competencia={comp}"));
        Assert.Contains(esp.GetProperty("ajustes").EnumerateArray(), a => a.GetProperty("id").GetGuid() == id);
        Assert.Equal("Falta", await SituacaoAsync(c.Membro.Cliente, comp, dia));

        var caixa = await Ler(await c.Coordenador.Cliente.GetAsync("/api/v1/ajustes?caixa=Aprovar"));
        var item = Assert.Single(caixa.EnumerateArray(), a => a.GetProperty("id").GetGuid() == id);
        Assert.True(item.GetProperty("podeAprovar").GetBoolean());

        var aprovado = await Ler(await c.Coordenador.Cliente.PostAsJsonAsync($"/api/v1/ajustes/{id}/aprovar", new { comentario = "Ok" }));
        Assert.Equal("Aprovado", aprovado.GetProperty("status").GetString());
        Assert.Contains("aprovado", banco.Emails.Ultimo(c.Membro.Email).Assunto);
        Assert.Equal("Abonado", await SituacaoAsync(c.Membro.Cliente, comp, dia));

        var homologado = await Ler(await c.Rh.PostAsJsonAsync($"/api/v1/ajustes/{id}/homologar", new { }));
        Assert.Equal("Homologado", homologado.GetProperty("status").GetString());

        var detalhe = await Ler(await c.Membro.Cliente.GetAsync($"/api/v1/ajustes/{id}"));
        Assert.Equal(["Solicitar", "Aprovar", "Homologar"],
            detalhe.GetProperty("historico").EnumerateArray().Select(e => e.GetProperty("acao").GetString()));
    }

    [Fact]
    public async Task Inclusao_aprovada_vira_marcacao_no_espelho()
    {
        var c = await CenarioAsync(BancoFixture.AdminA);
        var dia = DiaUtilPassado(2);
        var ids = new List<Guid>();
        foreach (var h in new[] { "08:00", "12:00", "13:00", "17:48" })
            ids.Add((await Ler(await c.Membro.Cliente.PostAsJsonAsync("/api/v1/ajustes", new
            {
                data = dia, tipo = "Incluir", motivoId = c.Motivos["Esquecimento de marcação"],
                justificativa = "Esqueci o crachá", dataHora = $"{dia:yyyy-MM-dd}T{h}:00",
            }), HttpStatusCode.Created)).GetProperty("id").GetGuid());

        var lote = await Ler(await c.Coordenador.Cliente.PostAsJsonAsync("/api/v1/ajustes/lote/aprovar", new { ids = ids.Append(Guid.NewGuid()) }));
        Assert.Equal(4, lote.EnumerateArray().Count(r => r.GetProperty("ok").GetBoolean()));
        Assert.Single(lote.EnumerateArray(), r => !r.GetProperty("ok").GetBoolean());

        var d = await DiaAsync(c.Membro.Cliente, dia.ToString("yyyy-MM"), dia);
        Assert.Equal("Normal", d.GetProperty("situacao").GetString());
        Assert.Equal(528, d.GetProperty("minutosTrabalhados").GetInt32());
        Assert.All(d.GetProperty("marcacoes").EnumerateArray(), m =>
        {
            Assert.Equal("Incluida", m.GetProperty("origem").GetString());
            Assert.True(m.GetProperty("aguardandoHomologacao").GetBoolean());
        });
    }

    [Fact]
    public async Task Regras_de_quem_aprova()
    {
        var c = await CenarioAsync(BancoFixture.AdminA);
        var dia = DiaUtilPassado(4);
        async Task<Guid> Pedir(HttpClient cli) => (await Ler(await cli.PostAsJsonAsync("/api/v1/ajustes", new
        {
            data = dia, tipo = "Abonar", motivoId = c.Motivos["Outros"], justificativa = "Motivo pessoal",
        }), HttpStatusCode.Created)).GetProperty("id").GetGuid();

        var doCoord = await Pedir(c.Coordenador.Cliente);
        var doFora = await Pedir(c.DeFora.Cliente);
        var doMembro = await Pedir(c.Membro.Cliente);

        await Erro(c.Coordenador.Cliente.PostAsJsonAsync($"/api/v1/ajustes/{doCoord}/aprovar", new { }), HttpStatusCode.Forbidden, "ajuste_proprio");
        await Erro(c.Coordenador.Cliente.PostAsJsonAsync($"/api/v1/ajustes/{doFora}/aprovar", new { }), HttpStatusCode.Forbidden, "sem_permissao");
        Assert.Equal(HttpStatusCode.Forbidden, (await c.Membro.Cliente.PostAsJsonAsync($"/api/v1/ajustes/{doMembro}/aprovar", new { })).StatusCode);
        await Erro(c.Coordenador.Cliente.PostAsJsonAsync($"/api/v1/ajustes/{doMembro}/rejeitar", new { comentario = "" }),
            HttpStatusCode.UnprocessableEntity, "comentario_obrigatorio");
        await Erro(c.Coordenador.Cliente.PostAsync($"/api/v1/ajustes/{doMembro}/cancelar", null), HttpStatusCode.UnprocessableEntity, "ajuste_nao_e_autor");

        // Dois cliques ao mesmo tempo: só um aprova.
        var respostas = await Task.WhenAll(
            c.Coordenador.Cliente.PostAsJsonAsync($"/api/v1/ajustes/{doMembro}/aprovar", new { }),
            c.Coordenador.Cliente.PostAsJsonAsync($"/api/v1/ajustes/{doMembro}/aprovar", new { }));
        Assert.Single(respostas, r => r.IsSuccessStatusCode);
        Assert.Contains(respostas, r => r.StatusCode is HttpStatusCode.Conflict or HttpStatusCode.UnprocessableEntity);

        // O RH (sem ser o autor) aprova o do coordenador: já sai homologado.
        var rh = await Ler(await c.Rh.PostAsJsonAsync($"/api/v1/ajustes/{doCoord}/aprovar", new { }));
        Assert.Equal("Homologado", rh.GetProperty("status").GetString());

        // Membro não vê o ajuste de outra pessoa.
        Assert.Equal(HttpStatusCode.Forbidden, (await c.Membro.Cliente.GetAsync($"/api/v1/ajustes/{doFora}")).StatusCode);
        // Autor cancela o próprio pendente.
        var cancelado = await Ler(await c.DeFora.Cliente.PostAsync($"/api/v1/ajustes/{doFora}/cancelar", null));
        Assert.Equal("Cancelado", cancelado.GetProperty("status").GetString());
    }

    [Fact]
    public async Task RH_lanca_para_outra_pessoa_ja_homologado_e_operador_nao_pode()
    {
        var c = await CenarioAsync(BancoFixture.AdminA);
        var dia = DiaUtilPassado(6);
        var corpo = new { colaboradorId = c.Membro.Id, data = dia, tipo = "Abonar", motivoId = c.Motivos["Outros"], justificativa = "Lançado pelo RH" };
        var r = await Ler(await c.Rh.PostAsJsonAsync("/api/v1/ajustes", corpo), HttpStatusCode.Created);
        Assert.Equal("Homologado", r.GetProperty("status").GetString());
        await Erro(c.DeFora.Cliente.PostAsJsonAsync("/api/v1/ajustes", corpo), HttpStatusCode.Forbidden, "sem_permissao");
    }

    [Fact]
    public async Task Desconsiderar_marcacao_de_hoje()
    {
        var c = await CenarioAsync(BancoFixture.AdminA);
        var token = (await Ler(await c.Membro.Cliente.PostAsJsonAsync("/api/v1/dispositivos", new { nome = "Teste", tipo = "Extensao" })))
            .GetProperty("token").GetString()!;
        await Ler(await Marcar(c.Membro.Cliente, token));
        await Task.Delay(1100);
        await Ler(await Marcar(c.Membro.Cliente, token));
        var hoje = await Ler(await c.Membro.Cliente.GetAsync("/api/v1/marcacoes/hoje"));
        var segunda = hoje.GetProperty("marcacoes")[1].GetProperty("id").GetGuid();
        var data = DateOnly.Parse(hoje.GetProperty("data").GetString()!);

        var corpo = new { data, tipo = "Desconsiderar", motivoId = c.Motivos["Marcação indevida ou em duplicidade"], justificativa = "Cliquei duas vezes", marcacaoId = segunda };
        var id = (await Ler(await c.Membro.Cliente.PostAsJsonAsync("/api/v1/ajustes", corpo), HttpStatusCode.Created)).GetProperty("id").GetGuid();
        await Erro(c.Membro.Cliente.PostAsJsonAsync("/api/v1/ajustes", corpo), HttpStatusCode.UnprocessableEntity, "ajuste_duplicado");
        await Erro(c.DeFora.Cliente.PostAsJsonAsync("/api/v1/ajustes", corpo with { }), HttpStatusCode.UnprocessableEntity, "marcacao_nao_encontrada");

        await Ler(await c.Coordenador.Cliente.PostAsJsonAsync($"/api/v1/ajustes/{id}/aprovar", new { }));
        var d = await DiaAsync(c.Membro.Cliente, "", data);
        var origens = d.GetProperty("marcacoes").EnumerateArray().Select(m => m.GetProperty("origem").GetString()).ToList();
        Assert.Equal(["Original", "Desconsiderada"], origens);
    }

    [Fact]
    public async Task Atestado_exige_anexo_antes_da_aprovacao()
    {
        var c = await CenarioAsync(BancoFixture.AdminA);
        var dia = DiaUtilPassado(8);
        var id = (await Ler(await c.Membro.Cliente.PostAsJsonAsync("/api/v1/ajustes", new
        {
            data = dia, tipo = "Abonar", motivoId = c.Motivos["Atestado médico"], justificativa = "Consulta médica",
            abonoInicio = "08:00", abonoFim = "10:00",
        }), HttpStatusCode.Created)).GetProperty("id").GetGuid();

        await Erro(c.Coordenador.Cliente.PostAsJsonAsync($"/api/v1/ajustes/{id}/aprovar", new { }), HttpStatusCode.UnprocessableEntity, "ajuste_sem_anexo");
        await Erro(Enviar(c.Membro.Cliente, id, "nota.txt", "texto qualquer"u8.ToArray()), HttpStatusCode.UnprocessableEntity, "anexo_tipo");

        var pdf = "%PDF-1.4\n%atestado de teste\n"u8.ToArray();
        var comAnexo = await Ler(await Enviar(c.Membro.Cliente, id, "atestado.pdf", pdf));
        Assert.Equal("atestado.pdf", comAnexo.GetProperty("anexo").GetProperty("nome").GetString());

        await Ler(await c.Coordenador.Cliente.PostAsJsonAsync($"/api/v1/ajustes/{id}/aprovar", new { }));
        var baixado = await c.Coordenador.Cliente.GetAsync($"/api/v1/ajustes/{id}/anexo");
        Assert.Equal("application/pdf", baixado.Content.Headers.ContentType?.MediaType);
        Assert.Equal(pdf, await baixado.Content.ReadAsByteArrayAsync());
        Assert.Equal(HttpStatusCode.Forbidden, (await c.DeFora.Cliente.GetAsync($"/api/v1/ajustes/{id}/anexo")).StatusCode);
    }

    [Fact]
    public async Task Fechamento_do_periodo_do_inicio_ao_fim()
    {
        // Empresa B: isolada dos outros testes de ajuste.
        var c = await CenarioAsync(BancoFixture.AdminB);
        var dia = DiaUtilPassado(1);
        var comp = dia.ToString("yyyy-MM");

        // Dia de início configurável enquanto nada foi fechado.
        await Ler(await c.Rh.PutAsJsonAsync("/api/v1/periodos/configuracao", new { diaInicioPeriodo = 21, exigeHomologacaoIndividual = false }));
        var esp21 = await Ler(await c.Membro.Cliente.GetAsync($"/api/v1/espelho?competencia={comp}"));
        Assert.Equal(21, DateOnly.Parse(esp21.GetProperty("de").GetString()!).Day);
        await Ler(await c.Rh.PutAsJsonAsync("/api/v1/periodos/configuracao", new { diaInicioPeriodo = 1, exigeHomologacaoIndividual = false }));

        var periodos = await Ler(await c.Rh.GetAsync("/api/v1/periodos"));
        Assert.True(periodos.GetArrayLength() >= 12);
        Assert.True(periodos[0].GetProperty("emCurso").GetBoolean());

        var pendente = (await Ler(await c.Membro.Cliente.PostAsJsonAsync("/api/v1/ajustes", new
        {
            data = dia, tipo = "Abonar", motivoId = c.Motivos["Outros"], justificativa = "Pendente no fechamento",
        }), HttpStatusCode.Created)).GetProperty("id").GetGuid();
        var aprovadoPeloCoord = (await Ler(await c.Membro.Cliente.PostAsJsonAsync("/api/v1/ajustes", new
        {
            data = dia.AddDays(1), tipo = "Abonar", motivoId = c.Motivos["Outros"], justificativa = "Aprovado pelo coordenador",
        }), HttpStatusCode.Created)).GetProperty("id").GetGuid();
        await Ler(await c.Coordenador.Cliente.PostAsJsonAsync($"/api/v1/ajustes/{aprovadoPeloCoord}/aprovar", new { }));

        var pend = await Ler(await c.Rh.GetAsync($"/api/v1/periodos/{comp}/pendencias"));
        Assert.False(pend.GetProperty("podeFechar").GetBoolean());
        Assert.Contains(pend.GetProperty("bloqueios").EnumerateArray(), b => b.GetString()!.Contains("com o gestor"));
        await Erro(c.Rh.PostAsync($"/api/v1/periodos/{comp}/fechar", null), HttpStatusCode.UnprocessableEntity, "periodo_com_pendencias");

        // Em fechamento: operador não pede mais; RH ainda lança.
        var emF = await Ler(await c.Rh.PostAsync($"/api/v1/periodos/{comp}/iniciar-fechamento", null));
        Assert.Equal("EmFechamento", emF.GetProperty("status").GetString());
        await Erro(c.Membro.Cliente.PostAsJsonAsync("/api/v1/ajustes", new
        {
            data = dia, tipo = "Abonar", motivoId = c.Motivos["Outros"], justificativa = "Tarde demais",
        }), HttpStatusCode.UnprocessableEntity, "periodo_em_fechamento");
        await Ler(await c.Rh.PostAsJsonAsync("/api/v1/ajustes", new
        {
            colaboradorId = c.Membro.Id, data = dia.AddDays(2), tipo = "Abonar", motivoId = c.Motivos["Outros"], justificativa = "Correção do RH",
        }), HttpStatusCode.Created);

        await Ler(await c.Coordenador.Cliente.PostAsJsonAsync($"/api/v1/ajustes/{pendente}/aprovar", new { }));

        var fechado = await Ler(await c.Rh.PostAsync($"/api/v1/periodos/{comp}/fechar", null));
        Assert.Equal("Fechado", fechado.GetProperty("status").GetString());
        Assert.Equal(64, fechado.GetProperty("hashFechamento").GetString()!.Length);
        Assert.Equal(1, fechado.GetProperty("numeroFechamento").GetInt32());

        // Aprovados viraram homologados no fechamento.
        var aj = await Ler(await c.Membro.Cliente.GetAsync($"/api/v1/ajustes/{aprovadoPeloCoord}"));
        Assert.Equal("Homologado", aj.GetProperty("ajuste").GetProperty("status").GetString());

        // O espelho agora é a foto.
        var foto = await Ler(await c.Membro.Cliente.GetAsync($"/api/v1/espelho?competencia={comp}"));
        Assert.Equal("Fechado", foto.GetProperty("periodo").GetProperty("status").GetString());
        Assert.Equal(fechado.GetProperty("hashFechamento").GetString(), foto.GetProperty("periodo").GetProperty("hashFechamento").GetString());
        Assert.Equal("Abonado", (await DiaAsync(c.Membro.Cliente, comp, dia)).GetProperty("situacao").GetString());

        // A foto não pode ser alterada pela aplicação.
        await using (var conn = await banco.ConexaoAppAsync(banco.EmpresaB))
        {
            await using var cmd = new NpgsqlCommand("UPDATE ponto.espelho_fechado SET hash = 'x'", conn);
            var ex = await Assert.ThrowsAsync<PostgresException>(() => cmd.ExecuteNonQueryAsync());
            Assert.Equal("42501", ex.SqlState);
        }

        await Erro(c.Rh.PostAsJsonAsync("/api/v1/ajustes", new
        {
            colaboradorId = c.Membro.Id, data = dia, tipo = "Abonar", motivoId = c.Motivos["Outros"], justificativa = "Depois de fechar",
        }), HttpStatusCode.UnprocessableEntity, "periodo_fechado");
        await Erro(c.Rh.PutAsJsonAsync("/api/v1/periodos/configuracao", new { diaInicioPeriodo = 21, exigeHomologacaoIndividual = false }),
            HttpStatusCode.UnprocessableEntity, "periodo_ja_fechado");

        await Erro(c.Rh.PostAsJsonAsync($"/api/v1/periodos/{comp}/reabrir", new { motivo = "" }), HttpStatusCode.UnprocessableEntity, "campo_obrigatorio");
        var reaberto = await Ler(await c.Rh.PostAsJsonAsync($"/api/v1/periodos/{comp}/reabrir", new { motivo = "Atestado entregue depois" }));
        Assert.Equal("Aberto", reaberto.GetProperty("status").GetString());
        var refechado = await Ler(await c.Rh.PostAsync($"/api/v1/periodos/{comp}/fechar", null));
        Assert.Equal(2, refechado.GetProperty("numeroFechamento").GetInt32());

        // Período em curso não fecha; operador não mexe em período.
        var atual = periodos[0].GetProperty("competencia").GetString();
        await Erro(c.Rh.PostAsync($"/api/v1/periodos/{atual}/fechar", null), HttpStatusCode.UnprocessableEntity, "periodo_com_pendencias");
        Assert.Equal(HttpStatusCode.Forbidden, (await c.Membro.Cliente.PostAsync($"/api/v1/periodos/{comp}/reabrir", null)).StatusCode);
    }

    // ---------- Apoio ----------

    private static async Task<JsonElement> DiaAsync(HttpClient cli, string comp, DateOnly dia)
    {
        var e = await Ler(await cli.GetAsync($"/api/v1/espelho?competencia={comp}"));
        return e.GetProperty("dias").EnumerateArray().Single(d => d.GetProperty("data").GetString() == dia.ToString("yyyy-MM-dd"));
    }

    private static async Task<string> SituacaoAsync(HttpClient cli, string comp, DateOnly dia) =>
        (await DiaAsync(cli, comp, dia)).GetProperty("situacao").GetString()!;

    private static Task<HttpResponseMessage> Enviar(HttpClient cli, Guid id, string nome, byte[] bytes)
    {
        var form = new MultipartFormDataContent { { new ByteArrayContent(bytes), "arquivo", nome } };
        return cli.PostAsync($"/api/v1/ajustes/{id}/anexo", form);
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

    private static Task<HttpResponseMessage> Marcar(HttpClient c, string dispositivo)
    {
        var req = new HttpRequestMessage(HttpMethod.Post, "/api/v1/marcacoes")
        {
            Content = JsonContent.Create(new { latitude = -23.5643m, longitude = -46.6529m, precisaoM = 20 }),
        };
        req.Headers.Add("X-Dispositivo-Token", dispositivo);
        return c.SendAsync(req);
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
