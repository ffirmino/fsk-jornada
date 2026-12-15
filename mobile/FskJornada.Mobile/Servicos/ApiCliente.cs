using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using System.Text.Json.Serialization.Metadata;
using FskJornada.Mobile.Modelos;

namespace FskJornada.Mobile.Servicos;

/// <summary>
/// Conversa com a API: põe o access token em cada chamada e, se ele venceu (401), troca pelo refresh
/// token uma vez e repete. Erros viram <see cref="ErroApi"/>, <see cref="SemConexao"/> ou <see cref="SessaoExpirada"/>.
/// </summary>
public sealed class ApiCliente(HttpClient http, Configuracao config, Cofre cofre)
{
    public const string CabecalhoDispositivo = "X-Dispositivo-Token";
    public const string CabecalhoIdempotencia = "Idempotency-Key";

    private readonly SemaphoreSlim _renovando = new(1, 1);

    // ---------- Autenticação ----------

    public async Task<SessaoEmitida> LoginAsync(string email, string senha, CancellationToken ct = default)
    {
        var r = await EnviarAsync(() => Requisicao(HttpMethod.Post, "auth/login", new LoginBody(email, senha), JsonApi.Default.LoginBody), autenticar: false, ct);
        return await LerAsync(r, JsonApi.Default.SessaoEmitida, ct);
    }

    /// <summary>Pede o link de senha nova por e-mail. A API responde igual para qualquer e-mail.</summary>
    public async Task EsqueciSenhaAsync(string email, CancellationToken ct = default)
    {
        using var r = await EnviarAsync(() => Requisicao(HttpMethod.Post, "auth/esqueci-senha", new EsqueciSenhaBody(email), JsonApi.Default.EsqueciSenhaBody), autenticar: false, ct);
    }

    public async Task SairAsync(CancellationToken ct = default)
    {
        var refresh = await cofre.RefreshAsync();
        if (refresh is null) return;
        try { await EnviarAsync(() => Requisicao(HttpMethod.Post, "auth/logout", new RefreshBody(refresh), JsonApi.Default.RefreshBody), autenticar: false, ct); }
        catch (Exception e) when (e is SemConexao or ErroApi) { /* sair funciona mesmo sem rede */ }
    }

    public Task<Eu> EuAsync(CancellationToken ct = default) => GetAsync("auth/me", JsonApi.Default.Eu, ct);

    public async Task<DispositivoRegistrado> RegistrarDispositivoAsync(string nome, CancellationToken ct = default)
    {
        var r = await EnviarAsync(() => Requisicao(HttpMethod.Post, "dispositivos", new DispositivoBody(nome, "Android"), JsonApi.Default.DispositivoBody), true, ct);
        return await LerAsync(r, JsonApi.Default.DispositivoRegistrado, ct);
    }

    // ---------- Ponto ----------

    public Task<MarcacoesDeHoje> HojeAsync(CancellationToken ct = default) => GetAsync("marcacoes/hoje", JsonApi.Default.MarcacoesDeHoje, ct);

    /// <summary>Registra o ponto. <paramref name="chave"/> torna o envio idempotente: reenviar devolve o mesmo comprovante.</summary>
    public async Task<Comprovante> MarcarAsync(NovaMarcacao m, string tokenDispositivo, Guid chave, CancellationToken ct = default)
    {
        var r = await EnviarAsync(() =>
        {
            var req = Requisicao(HttpMethod.Post, "marcacoes", m, JsonApi.Default.NovaMarcacao);
            req.Headers.Add(CabecalhoDispositivo, tokenDispositivo);
            req.Headers.Add(CabecalhoIdempotencia, chave.ToString());
            return req;
        }, true, ct);
        return await LerAsync(r, JsonApi.Default.Comprovante, ct);
    }

    public Task<Espelho> EspelhoAsync(string competencia, CancellationToken ct = default) =>
        GetAsync($"espelho?competencia={Uri.EscapeDataString(competencia)}", JsonApi.Default.Espelho, ct);

    /// <summary>Meu aceite da competência; nulo quando o período ainda não foi fechado (a API responde 204).</summary>
    public async Task<Aceite?> AceiteAsync(string competencia, CancellationToken ct = default)
    {
        var r = await EnviarAsync(() => Requisicao(HttpMethod.Get, $"aceites/{Uri.EscapeDataString(competencia)}"), true, ct);
        if (r.StatusCode == HttpStatusCode.NoContent) { r.Dispose(); return null; }
        return await LerAsync(r, JsonApi.Default.Aceite, ct);
    }

    public async Task<Aceite> ResponderAceiteAsync(string competencia, bool deAcordo, string? motivo, CancellationToken ct = default)
    {
        var corpo = new ResponderAceiteBody(deAcordo ? "Aceito" : "Contestado", motivo, "Android");
        var r = await EnviarAsync(() => Requisicao(HttpMethod.Post, $"aceites/{Uri.EscapeDataString(competencia)}", corpo, JsonApi.Default.ResponderAceiteBody), true, ct);
        return await LerAsync(r, JsonApi.Default.Aceite, ct);
    }

    // ---------- Atestados ----------

    public Task<List<AtestadoApp>> MeusAtestadosAsync(CancellationToken ct = default) =>
        GetAsync("atestados?caixa=Meus", JsonApi.Default.ListAtestadoApp, ct);

    /// <summary>Envia o atestado (foto ou PDF) em multipart. Usa um cliente com prazo maior: a foto pode subir devagar no 4G.</summary>
    public async Task<AtestadoApp> EnviarAtestadoAsync(NovoAtestado a, byte[] arquivo, string nome, string tipoConteudo, CancellationToken ct = default)
    {
        HttpRequestMessage Criar()
        {
            var form = new MultipartFormDataContent
            {
                { new StringContent(a.Tipo), "tipo" },
                { new StringContent(a.Inicio.ToString("yyyy-MM-dd")), "inicio" },
                { new StringContent(a.Fim.ToString("yyyy-MM-dd")), "fim" },
            };
            if (a.HoraInicio is { } hi) form.Add(new StringContent(hi.ToString("HH:mm")), "horaInicio");
            if (a.HoraFim is { } hf) form.Add(new StringContent(hf.ToString("HH:mm")), "horaFim");
            if (!string.IsNullOrWhiteSpace(a.Observacao)) form.Add(new StringContent(a.Observacao.Trim()), "observacao");
            var conteudo = new ByteArrayContent(arquivo);
            conteudo.Headers.ContentType = new MediaTypeHeaderValue(tipoConteudo);
            form.Add(conteudo, "arquivo", nome);
            var req = Requisicao(HttpMethod.Post, "atestados");
            req.Content = form;
            return req;
        }
        var r = await EnviarAsync(Criar, true, ct, _envioLongo);
        return await LerAsync(r, JsonApi.Default.AtestadoApp, ct);
    }

    public async Task<AtestadoApp> CancelarAtestadoAsync(Guid id, CancellationToken ct = default)
    {
        var r = await EnviarAsync(() => Requisicao(HttpMethod.Post, $"atestados/{id}/cancelar"), true, ct);
        return await LerAsync(r, JsonApi.Default.AtestadoApp, ct);
    }

    private static readonly HttpClient _envioLongo = new() { Timeout = TimeSpan.FromSeconds(120) };

    // ---------- Infra ----------

    private async Task<T> GetAsync<T>(string caminho, JsonTypeInfo<T> tipo, CancellationToken ct)
    {
        var r = await EnviarAsync(() => Requisicao(HttpMethod.Get, caminho), true, ct);
        return await LerAsync(r, tipo, ct);
    }

    private HttpRequestMessage Requisicao(HttpMethod metodo, string caminho) =>
        new(metodo, new Uri($"{config.EnderecoApi}/api/v1/{caminho}"));

    private HttpRequestMessage Requisicao<T>(HttpMethod metodo, string caminho, T corpo, JsonTypeInfo<T> tipo)
    {
        var req = Requisicao(metodo, caminho);
        req.Content = JsonContent.Create(corpo, tipo);
        return req;
    }

    /// <summary>A requisição é criada por uma função porque pode ser enviada duas vezes (antes e depois de renovar o token).</summary>
    private async Task<HttpResponseMessage> EnviarAsync(Func<HttpRequestMessage> criar, bool autenticar, CancellationToken ct, HttpClient? cliente = null)
    {
        var r = await TransmitirAsync(criar(), autenticar, ct, cliente);
        if (r.StatusCode == HttpStatusCode.Unauthorized && autenticar)
        {
            r.Dispose();
            await RenovarAsync(ct);
            r = await TransmitirAsync(criar(), autenticar, ct, cliente);
            if (r.StatusCode == HttpStatusCode.Unauthorized) throw new SessaoExpirada();
        }
        if (!r.IsSuccessStatusCode) throw await ErroAsync(r, ct);
        return r;
    }

    private async Task<HttpResponseMessage> TransmitirAsync(HttpRequestMessage req, bool autenticar, CancellationToken ct, HttpClient? cliente = null)
    {
        if (autenticar && await cofre.AccessAsync() is { } token)
            req.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
        try
        {
            return await (cliente ?? http).SendAsync(req, ct);
        }
        catch (Exception e) when (e is HttpRequestException or TaskCanceledException or IOException && !ct.IsCancellationRequested)
        {
            throw new SemConexao(e);
        }
    }

    /// <summary>Troca o refresh token por um par novo. Só uma renovação por vez (várias telas podem pedir juntas).</summary>
    private async Task RenovarAsync(CancellationToken ct)
    {
        await _renovando.WaitAsync(ct);
        try
        {
            var refresh = await cofre.RefreshAsync() ?? throw new SessaoExpirada();
            var r = await TransmitirAsync(Requisicao(HttpMethod.Post, "auth/refresh", new RefreshBody(refresh), JsonApi.Default.RefreshBody), false, ct);
            if (!r.IsSuccessStatusCode)
            {
                if ((int)r.StatusCode is 400 or 401 or 403) throw new SessaoExpirada();
                throw await ErroAsync(r, ct);
            }
            var s = await LerAsync(r, JsonApi.Default.SessaoEmitida, ct);
            await cofre.GuardarSessaoAsync(s.AccessToken, s.RefreshToken);
        }
        finally
        {
            _renovando.Release();
        }
    }

    private static async Task<T> LerAsync<T>(HttpResponseMessage r, JsonTypeInfo<T> tipo, CancellationToken ct)
    {
        using (r)
            return await r.Content.ReadFromJsonAsync(tipo, ct) ?? throw new ErroApi("Resposta vazia do servidor.", null, (int)r.StatusCode);
    }

    private static async Task<Exception> ErroAsync(HttpResponseMessage r, CancellationToken ct)
    {
        using (r)
        {
            var status = (int)r.StatusCode;
            if (status >= 500 || status == 502 || status == 503) return new SemConexao();
            Problema? p = null;
            try { p = await r.Content.ReadFromJsonAsync(JsonApi.Default.Problema, ct); } catch (JsonException) { }
            var mensagem = p?.Title ?? status switch
            {
                403 => "Você não tem permissão para isso.",
                429 => "Muitas tentativas. Aguarde um minuto.",
                _ => "O servidor recusou a operação.",
            };
            return new ErroApi(mensagem, p?.Codigo, status);
        }
    }
}
