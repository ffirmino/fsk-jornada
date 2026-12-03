using System.IO.Compression;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using FskJornada.Application.Abstracoes;
using FskJornada.Application.Comum;
using FskJornada.Application.Fiscal;
using FskJornada.Application.Ponto;
using FskJornada.Application.Relatorios;
using FskJornada.Domain.Comum;
using FskJornada.Domain.Contabilidade;
using FskJornada.Domain.Core;
using FskJornada.Domain.Ponto;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;

namespace FskJornada.Application.Contabilidade;

public sealed record ConfiguracaoContabilidadeDto(
    bool Configurada, string Escritorio, IReadOnlyList<string> Emails, SistemaFolha Sistema, FormatoHorasFolha FormatoHoras,
    string? CodigoEmpresa, IReadOnlyDictionary<EventoFolha, string> Rubricas, bool EnviarAoFechar, int ValidadeLinkDias, bool IncluirAtestados);

public sealed record SalvarConfiguracaoContabilidade(
    string Escritorio, IReadOnlyList<string> Emails, SistemaFolha Sistema, FormatoHorasFolha FormatoHoras, string? CodigoEmpresa,
    Dictionary<EventoFolha, string>? Rubricas, bool EnviarAoFechar, int ValidadeLinkDias, bool IncluirAtestados);

public sealed record ArquivoDoPacote(string Nome, long Tamanho, string Descricao);

public sealed record EnvioDto(
    Guid Id, string Competencia, int NumeroFechamento, StatusEnvio Status, bool Automatico, string Escritorio, IReadOnlyList<string> Destinatarios,
    DateTimeOffset CriadoEm, DateTimeOffset? EnviadoEm, DateTimeOffset ExpiraEm, bool Expirado, long Tamanho,
    IReadOnlyList<ArquivoDoPacote> Arquivos, int Downloads, DateTimeOffset? UltimoDownloadEm, DateTimeOffset? ConfirmadoEm,
    string? ConfirmadoPor, string? Erro, string? Link, bool EmailEnviado);

public sealed record DownloadDto(DateTimeOffset Em, string? Ip, string? UserAgent);

public sealed record PacotePublicoDto(
    string Empresa, string Escritorio, string Competencia, int NumeroFechamento, DateTimeOffset GeradoEm, DateTimeOffset ExpiraEm,
    long Tamanho, string? Hash, IReadOnlyList<ArquivoDoPacote> Arquivos, DateTimeOffset? ConfirmadoEm, string? ConfirmadoPor);

public sealed record ConfirmarRecebimento(string Token, string Nome);

/// <summary>Leva a geração do pacote para segundo plano (Hangfire) ou executa na hora (sem rotinas).</summary>
public interface IFilaContabilidade
{
    Task EnfileirarAsync(Guid tenantId, Guid envioId, CancellationToken ct);
}

/// <summary>
/// Envio do mês para a contabilidade: um pacote .zip com a folha (CSV e o arquivo de importação do sistema do
/// escritório), as ocorrências, os espelhos em PDF assinado, o AFD e o AEJ (com .p7s) e os atestados aceitos.
/// O escritório recebe um link por e-mail; cada download fica registrado e ele confirma o recebimento.
/// </summary>
public sealed class ContabilidadeCasosDeUso(
    IJornadaDbContext db, IContextoExecucao contexto, IContextoSessao sessao, IRelogio relogio, EscopoColaboradores escopo,
    IEmissorTokens tokens, IEnviadorEmail email, IConfiguracaoPortal portal, IArmazenamentoArquivos arquivos, IFilaContabilidade fila)
{
    private static readonly DomainException LinkInvalido = new("Este link expirou ou foi revogado. Peça um novo à empresa.", "link_invalido");

    // ---------- Configuração ----------

    public async Task<ConfiguracaoContabilidadeDto> ConfiguracaoAsync(CancellationToken ct)
    {
        var c = await db.ConfiguracoesContabilidade.AsNoTracking().FirstOrDefaultAsync(ct);
        return c is null
            ? new ConfiguracaoContabilidadeDto(false, "", [], SistemaFolha.Generico, FormatoHorasFolha.HorasMinutos, null,
                new Dictionary<EventoFolha, string>(), false, 30, true)
            : Dto(c);
    }

    public async Task<ConfiguracaoContabilidadeDto> ConfigurarAsync(SalvarConfiguracaoContabilidade cmd, CancellationToken ct)
    {
        var c = await db.ConfiguracoesContabilidade.FirstOrDefaultAsync(ct);
        if (c is null)
        {
            c = new ConfiguracaoContabilidade(cmd.Escritorio, cmd.Emails);
            db.ConfiguracoesContabilidade.Add(c);
        }
        c.Atualizar(cmd.Escritorio, cmd.Emails, cmd.Sistema, cmd.FormatoHoras, cmd.CodigoEmpresa,
            cmd.Rubricas ?? new Dictionary<EventoFolha, string>(), cmd.EnviarAoFechar, cmd.ValidadeLinkDias, cmd.IncluirAtestados);
        await db.SaveChangesAsync(ct);
        return Dto(c);
    }

    // ---------- Envios ----------

    public async Task<IReadOnlyList<EnvioDto>> ListarAsync(CancellationToken ct)
    {
        var lista = await db.EnviosContabilidade.AsNoTracking().OrderByDescending(e => e.CriadoEm).Take(60).ToListAsync(ct);
        return lista.Select(e => Dto(e, null, false)).ToList();
    }

    public async Task<IReadOnlyList<DownloadDto>> DownloadsAsync(Guid envioId, CancellationToken ct) =>
        await db.DownloadsPacote.AsNoTracking().Where(d => d.EnvioId == envioId).OrderByDescending(d => d.Em)
            .Select(d => new DownloadDto(d.Em, d.Ip, d.UserAgent)).ToListAsync(ct);

    /// <summary>Gera e envia o pacote de uma competência fechada.</summary>
    public async Task<EnvioDto> EnviarAsync(string competencia, CancellationToken ct) =>
        await CriarAsync(competencia, automatico: false, ct);

    /// <summary>Chamado no fechamento: só envia se a empresa ligou o envio automático.</summary>
    internal async Task AoFecharAsync(string competencia, CancellationToken ct)
    {
        var cfg = await db.ConfiguracoesContabilidade.AsNoTracking().FirstOrDefaultAsync(ct);
        if (cfg is { EnviarAoFechar: true }) await CriarAsync(competencia, automatico: true, ct);
    }

    private async Task<EnvioDto> CriarAsync(string competencia, bool automatico, CancellationToken ct)
    {
        var cfg = await db.ConfiguracoesContabilidade.AsNoTracking().FirstOrDefaultAsync(ct)
                  ?? throw new DomainException("Configure a contabilidade antes de enviar (escritório e e-mails).", "contabilidade_sem_configuracao");
        var tenantId = contexto.TenantId ?? throw new TenantNaoInformadoException();
        var tenant = await db.Tenants.AsNoTracking().FirstAsync(t => t.Id == tenantId, ct);
        var comp = DateOnly.ParseExact(competencia + "-01", "yyyy-MM-dd").ToString("yyyy-MM");
        var periodo = await db.Periodos.AsNoTracking().FirstOrDefaultAsync(p => p.Competencia == DateOnly.ParseExact(comp + "-01", "yyyy-MM-dd"), ct);
        if (periodo is not { Status: StatusPeriodo.Fechado })
            throw new DomainException("Só dá para enviar um mês fechado: os números da folha precisam estar definitivos.", "periodo_nao_fechado");

        // O link de verdade nasce quando o pacote fica pronto (o token não é guardado; só o hash).
        var envio = new EnvioContabilidade(comp, periodo.NumeroFechamento, tenant.RazaoSocial, cfg.Escritorio, cfg.ListaEmails,
            automatico ? Rotinas.RotinaPorEmpresa.UsuarioSistema : escopo.UsuarioId, automatico, tokens.Hash(tokens.NovoRefresh()),
            relogio.Agora.AddDays(cfg.ValidadeLinkDias));
        db.EnviosContabilidade.Add(envio);
        await db.SaveChangesAsync(ct);
        await fila.EnfileirarAsync(tenantId, envio.Id, ct);

        var atual = await db.EnviosContabilidade.AsNoTracking().FirstAsync(e => e.Id == envio.Id, ct);
        return Dto(atual, null, atual.Status == StatusEnvio.Enviado);
    }

    /// <summary>Novo link (o anterior para de valer), novo prazo e o e-mail de novo.</summary>
    public async Task<EnvioDto> ReenviarAsync(Guid id, CancellationToken ct)
    {
        var e = await db.EnviosContabilidade.FirstOrDefaultAsync(x => x.Id == id, ct) ?? throw NaoEncontrado();
        var cfg = await db.ConfiguracoesContabilidade.AsNoTracking().FirstOrDefaultAsync(ct);
        var token = tokens.NovoRefresh();
        e.RenovarLink(tokens.Hash(token), relogio.Agora.AddDays(cfg?.ValidadeLinkDias ?? 30));
        await db.SaveChangesAsync(ct);
        var tenant = await db.Tenants.AsNoTracking().FirstAsync(t => t.Id == e.TenantId, ct);
        var ok = await EnviarEmailsAsync(tenant, e, Link(token), ct);
        if (ok && e.Status == StatusEnvio.Falhou) { e.MarcarEnviado(relogio.Agora); await db.SaveChangesAsync(ct); }
        return Dto(e, Link(token), ok);
    }

    public async Task<EnvioDto> RevogarAsync(Guid id, CancellationToken ct)
    {
        var e = await db.EnviosContabilidade.FirstOrDefaultAsync(x => x.Id == id, ct) ?? throw NaoEncontrado();
        e.Revogar();
        await db.SaveChangesAsync(ct);
        return Dto(e, null, false);
    }

    /// <summary>O RH baixa o próprio pacote (não conta como download do escritório).</summary>
    public async Task<(Stream Conteudo, string Nome)> BaixarAsync(Guid id, CancellationToken ct)
    {
        var e = await db.EnviosContabilidade.AsNoTracking().FirstOrDefaultAsync(x => x.Id == id, ct) ?? throw NaoEncontrado();
        if (e.ArquivoCaminho is null) throw new DomainException("O pacote ainda não foi gerado.", "pacote_indisponivel");
        var s = await arquivos.AbrirAsync(e.ArquivoCaminho, ct) ?? throw new DomainException("Arquivo do pacote não encontrado.", "anexo_sumiu");
        return (s, NomeZip(e));
    }

    // ---------- Link público (escritório de contabilidade) ----------

    public async Task<PacotePublicoDto> PublicoAsync(string token, CancellationToken ct)
    {
        var e = await PorTokenAsync(token, ct);
        return new PacotePublicoDto(e.Empresa, e.Escritorio, e.Competencia, e.NumeroFechamento, e.EnviadoEm ?? e.CriadoEm, e.ExpiraEm,
            e.ArquivoTamanho, e.ArquivoHash, Arquivos(e), e.ConfirmadoEm, e.ConfirmadoPor);
    }

    public async Task<(Stream Conteudo, string Nome)> DownloadPublicoAsync(string token, string? ip, string? userAgent, CancellationToken ct)
    {
        var e = await PorTokenAsync(token, ct);
        var s = await arquivos.AbrirAsync(e.ArquivoCaminho!, ct) ?? throw new DomainException("Arquivo do pacote não encontrado.", "anexo_sumiu");
        e.RegistrarDownload(relogio.Agora);
        db.DownloadsPacote.Add(new DownloadPacote(e.TenantId, e.Id, relogio.Agora, ip, userAgent));
        await db.SaveChangesAsync(ct);
        return (s, NomeZip(e));
    }

    public async Task<PacotePublicoDto> ConfirmarAsync(ConfirmarRecebimento cmd, CancellationToken ct)
    {
        var e = await PorTokenAsync(cmd.Token, ct);
        e.ConfirmarRecebimento(cmd.Nome, relogio.Agora);
        await db.SaveChangesAsync(ct);
        return await PublicoAsync(cmd.Token, ct);
    }

    private async Task<EnvioContabilidade> PorTokenAsync(string token, CancellationToken ct)
    {
        if (string.IsNullOrWhiteSpace(token) || token.Length > 200) throw LinkInvalido;
        var hash = tokens.Hash(token);
        var e = await db.EnviosContabilidade.IgnoreQueryFilters().FirstOrDefaultAsync(x => x.TokenHash == hash, ct);
        if (e is null || !e.Disponivel(relogio.Agora)) throw LinkInvalido;
        // A partir daqui, as tabelas com RLS enxergam só a empresa do pacote.
        sessao.Assumir(Rotinas.RotinaPorEmpresa.UsuarioSistema, e.TenantId);
        return e;
    }

    // ---------- E-mail ----------

    internal async Task<bool> EnviarEmailsAsync(Tenant tenant, EnvioContabilidade e, string link, CancellationToken ct)
    {
        var ok = true;
        foreach (var para in e.Destinatarios.Split(';', StringSplitOptions.RemoveEmptyEntries))
        {
            try { await email.EnviarAsync(Mensagem(tenant, e, para, link), ct); }
            catch (Exception) { ok = false; }
        }
        return ok;
    }

    private static MensagemEmail Mensagem(Tenant empresa, EnvioContabilidade e, string para, string link)
    {
        var mes = Mes(e.Competencia);
        var corpo = $"""
            <p>Olá, {ModeloEmail.H(e.Escritorio)}!</p>
            <p><b>{ModeloEmail.H(empresa.NomeExibicao)}</b> enviou o fechamento do ponto de <b>{ModeloEmail.H(mes)}</b> para a folha.</p>
            <p>No pacote: resumo da folha (CSV e arquivo de importação), ocorrências, espelhos de ponto em PDF assinado,
               AFD e AEJ da Portaria 671 e os atestados aceitos no mês.</p>
            {ModeloEmail.Botao(empresa, link, "Abrir o pacote")}
            <p>O link vale até {e.ExpiraEm.ToOffset(TimeSpan.FromHours(-3)):dd/MM/yyyy}. Depois de baixar, confirme o recebimento na mesma página.</p>
            <p style="font-size:12px;color:#5f6f74">Se o botão não funcionar, copie este endereço no navegador:<br>{ModeloEmail.H(link)}</p>
            """;
        return new MensagemEmail(para, e.Escritorio, $"Ponto de {mes} — {empresa.NomeExibicao}", ModeloEmail.Moldura(empresa, corpo),
            $"{empresa.NomeExibicao} enviou o fechamento do ponto de {mes}. Abra o pacote em: {link}");
    }

    // ---------- Apoio ----------

    /// <summary>Pacote pronto: gera o link (novo token), marca como enviado e manda o e-mail.</summary>
    internal async Task<bool> PublicarAsync(Guid envioId, CancellationToken ct)
    {
        var e = await db.EnviosContabilidade.FirstAsync(x => x.Id == envioId, ct);
        var cfg = await db.ConfiguracoesContabilidade.AsNoTracking().FirstOrDefaultAsync(ct);
        var token = tokens.NovoRefresh();
        e.RenovarLink(tokens.Hash(token), relogio.Agora.AddDays(cfg?.ValidadeLinkDias ?? 30));
        e.MarcarEnviado(relogio.Agora);
        await db.SaveChangesAsync(ct);
        var tenant = await db.Tenants.AsNoTracking().FirstAsync(t => t.Id == e.TenantId, ct);
        return await EnviarEmailsAsync(tenant, e, Link(token), ct);
    }

    internal string Link(string token) => $"{portal.UrlBase.TrimEnd('/')}/pacote?token={Uri.EscapeDataString(token)}";

    private static string NomeZip(EnvioContabilidade e) =>
        $"ponto-{e.Competencia}-{new string(e.Empresa.Where(char.IsLetterOrDigit).Take(30).ToArray()).ToLowerInvariant()}.zip";

    private static IReadOnlyList<ArquivoDoPacote> Arquivos(EnvioContabilidade e) =>
        JsonSerializer.Deserialize<List<ArquivoDoPacote>>(e.Conteudo, JsonSerializerOptions.Web) ?? [];

    private EnvioDto Dto(EnvioContabilidade e, string? link, bool emailOk) => new(
        e.Id, e.Competencia, e.NumeroFechamento, e.Status, e.Automatico, e.Escritorio,
        e.Destinatarios.Split(';', StringSplitOptions.RemoveEmptyEntries), e.CriadoEm, e.EnviadoEm, e.ExpiraEm, relogio.Agora >= e.ExpiraEm,
        e.ArquivoTamanho, Arquivos(e), e.Downloads, e.UltimoDownloadEm, e.ConfirmadoEm, e.ConfirmadoPor, e.Erro, link, emailOk);

    private static ConfiguracaoContabilidadeDto Dto(ConfiguracaoContabilidade c) => new(true, c.Escritorio, c.ListaEmails, c.Sistema,
        c.FormatoHoras, c.CodigoEmpresa, c.MapaRubricas, c.EnviarAoFechar, c.ValidadeLinkDias, c.IncluirAtestados);

    internal static string Mes(string competencia) =>
        DateOnly.ParseExact(competencia + "-01", "yyyy-MM-dd").ToString("MMMM 'de' yyyy", System.Globalization.CultureInfo.GetCultureInfo("pt-BR"));

    private static DomainException NaoEncontrado() => new("Envio não encontrado.", "nao_encontrado");
}

/// <summary>
/// Monta o .zip do mês, guarda e manda o e-mail. Roda num escopo próprio, com a empresa do envio assumida
/// (Hangfire ou na hora, conforme as rotinas).
/// </summary>
public sealed class GeradorPacoteContabilidade(
    IJornadaDbContext db, IRelogio relogio, EspelhoCasosDeUso espelho, RelatoriosCasosDeUso relatorios, FiscalCasosDeUso fiscal,
    IGeradorEspelhoPdf espelhosPdf, IArmazenamentoArquivos arquivos, IEnumerable<IExportadorFolha> exportadores, IAssinadorDigital assinador)
{
    public async Task GerarAsync(Guid envioId, CancellationToken ct)
    {
        var e = await db.EnviosContabilidade.FirstAsync(x => x.Id == envioId, ct);
        var cfg = await db.ConfiguracoesContabilidade.AsNoTracking().FirstAsync(ct);
        var faixa = await espelho.FaixaAsync(e.Competencia, ct);
        var conteudo = new List<ArquivoDoPacote>();
        var avisos = new List<string>();
        using var ms = new MemoryStream();
        using (var zip = new ZipArchive(ms, ZipArchiveMode.Create, leaveOpen: true))
        {
            void Add(string nome, byte[] bytes, string descricao)
            {
                var entrada = zip.CreateEntry(nome, CompressionLevel.Optimal);
                using (var s = entrada.Open()) s.Write(bytes);
                conteudo.Add(new ArquivoDoPacote(nome, bytes.LongLength, descricao));
            }

            var folha = await relatorios.FolhaAsync(e.Competencia, ct);
            var (folhaCsv, folhaNome) = await relatorios.FolhaCsvAsync(e.Competencia, ct);
            Add("folha/" + folhaNome, folhaCsv, "Resumo da folha por pessoa (horas extras, noturno, faltas, atrasos, DSR, banco)");
            var exportador = exportadores.FirstOrDefault(x => x.Sistema == cfg.Sistema) ?? exportadores.First(x => x.Sistema == SistemaFolha.Generico);
            var eventos = exportador.Gerar(folha, cfg);
            Add("folha/" + eventos.Nome, eventos.Conteudo, cfg.Sistema == SistemaFolha.Dominio
                ? $"Importação no Domínio Folha (Utilitários › Importação › de Arquivo Texto › de Lançamentos): {eventos.Lancamentos} lançamentos"
                : $"Lançamentos por evento e rubrica: {eventos.Lancamentos} linhas");
            avisos.AddRange(eventos.Avisos);
            if (cfg.Sistema != SistemaFolha.Generico)
            {
                var generico = exportadores.First(x => x.Sistema == SistemaFolha.Generico).Gerar(folha, cfg);
                Add("folha/" + generico.Nome, generico.Conteudo, "Os mesmos lançamentos em CSV, para conferência");
            }
            var (ocCsv, ocNome) = await relatorios.OcorrenciasCsvAsync(e.Competencia, ct);
            Add("folha/" + ocNome, ocCsv, "Ocorrências do mês dia a dia");

            var (_, espelhos, _) = await espelho.TodosAsync(faixa, ct);
            var pdf = await espelhosPdf.GerarAsync(espelhos.Values.Where(x => x.Dias.Count > 0).OrderBy(x => x.Colaborador.Nome).ToList(), ct);
            Add($"espelhos/espelhos-{e.Competencia}.pdf", pdf, $"Espelhos de ponto de {espelhos.Count} pessoas, PDF assinado (PAdES)");

            var afd = await fiscal.AfdAsync(faixa.De, faixa.Ate, ct);
            Add("fiscal/" + afd.Nome, afd.Conteudo, "AFD da Portaria 671 (marcações com hash encadeado) com a assinatura .p7s");
            var aej = await fiscal.AejAsync(e.Competencia, ct);
            Add("fiscal/" + aej.Nome, aej.Conteudo, "AEJ da Portaria 671 (jornada tratada) com a assinatura .p7s");

            if (cfg.IncluirAtestados)
            {
                var atestados = await (
                    from a in db.Atestados.AsNoTracking()
                    join c in db.Colaboradores.AsNoTracking() on a.ColaboradorId equals c.Id
                    where a.Status == StatusAtestado.Aceito && a.Inicio <= faixa.Ate && a.Fim >= faixa.De
                    orderby c.Nome, a.Inicio
                    select new { a.ArquivoCaminho, a.ArquivoNome, a.Inicio, a.Fim, a.Tipo, c.Nome }).ToListAsync(ct);
                var n = 0;
                foreach (var a in atestados)
                {
                    await using var s = await arquivos.AbrirAsync(a.ArquivoCaminho, ct);
                    if (s is null) { avisos.Add($"Atestado de {a.Nome} ({a.Inicio:dd/MM}) não encontrado no armazenamento."); continue; }
                    using var b = new MemoryStream();
                    await s.CopyToAsync(b, ct);
                    var ext = Path.GetExtension(a.ArquivoNome);
                    var nome = $"atestados/{++n:00}-{Seguro(a.Nome)}-{a.Inicio:yyyyMMdd}{(a.Fim != a.Inicio ? $"-a-{a.Fim:yyyyMMdd}" : "")}{ext}";
                    Add(nome, b.ToArray(), $"{a.Tipo} de {a.Nome}, {a.Inicio:dd/MM}{(a.Fim != a.Inicio ? $" a {a.Fim:dd/MM}" : "")}");
                }
            }

            var leia = LeiaMe(e, faixa, conteudo, avisos, cfg);
            Add("LEIA-ME.txt", leia, "Resumo do pacote, avisos e o SHA-256 de cada arquivo");
        }

        var bytes = ms.ToArray();
        var hash = Convert.ToHexStringLower(SHA256.HashData(bytes));
        var caminho = $"{e.TenantId:N}/contabilidade/{e.Competencia}/{e.Id:N}.zip";
        await arquivos.SalvarAsync(caminho, new MemoryStream(bytes), ct);
        e.Gerado(caminho, bytes.LongLength, hash, JsonSerializer.Serialize(conteudo, JsonSerializerOptions.Web));
        await db.SaveChangesAsync(ct);

        byte[] LeiaMe(EnvioContabilidade env, FaixaApuracao f, List<ArquivoDoPacote> itens, List<string> av, ConfiguracaoContabilidade c)
        {
            var sb = new StringBuilder();
            sb.AppendLine($"PONTO DE {ContabilidadeCasosDeUso.Mes(env.Competencia).ToUpperInvariant()} — {env.Empresa}");
            sb.AppendLine($"CNPJ {f.Tenant.Cnpj} · período {f.De:dd/MM/yyyy} a {f.Ate:dd/MM/yyyy} · fechamento nº {env.NumeroFechamento}");
            sb.AppendLine($"Gerado em {relogio.Agora.ToOffset(TimeSpan.FromHours(-3)):dd/MM/yyyy HH:mm} pelo FSK Jornada para {env.Escritorio}.");
            sb.AppendLine($"Sistema de folha: {(c.Sistema == SistemaFolha.Dominio ? "Domínio" : "genérico (CSV)")} · horas em {(c.FormatoHoras == FormatoHorasFolha.Decimal ? "decimal" : "horas e minutos")}.");
            sb.AppendLine($"Assinatura digital: {assinador.Certificado.Titular}{(assinador.Certificado.Teste ? " (CERTIFICADO DE TESTE)" : "")}.");
            sb.AppendLine();
            sb.AppendLine("ARQUIVOS");
            foreach (var i in itens) sb.AppendLine($"- {i.Nome} ({i.Tamanho.ToString("N0", System.Globalization.CultureInfo.GetCultureInfo("pt-BR"))} bytes): {i.Descricao}");
            if (av.Count > 0)
            {
                sb.AppendLine();
                sb.AppendLine("AVISOS");
                foreach (var a in av) sb.AppendLine("- " + a);
            }
            return [.. Encoding.UTF8.GetPreamble(), .. Encoding.UTF8.GetBytes(sb.ToString().Replace("\n", "\r\n").Replace("\r\r\n", "\r\n"))];
        }
    }

    private static string Seguro(string s) => new string(s.Normalize(NormalizationForm.FormD)
        .Where(ch => char.IsAsciiLetterOrDigit(ch) || ch == ' ').ToArray()).Trim().Replace(' ', '-').ToLowerInvariant();
}

/// <summary>Ponto de entrada da fila: escopo próprio, empresa do envio, gera o pacote e manda o e-mail.</summary>
public sealed class ExecutorPacoteContabilidade(IServiceScopeFactory escopos, ILogger<ExecutorPacoteContabilidade> log)
{
    public async Task ExecutarAsync(Guid tenantId, Guid envioId, CancellationToken ct)
    {
        using var escopo = escopos.CreateScope();
        var sp = escopo.ServiceProvider;
        sp.GetRequiredService<IContextoSessao>().Assumir(Rotinas.RotinaPorEmpresa.UsuarioSistema, tenantId);
        var db = sp.GetRequiredService<IJornadaDbContext>();
        try
        {
            await sp.GetRequiredService<GeradorPacoteContabilidade>().GerarAsync(envioId, ct);
            if (!await sp.GetRequiredService<ContabilidadeCasosDeUso>().PublicarAsync(envioId, ct))
                log.LogWarning("Pacote {Id} gerado, mas o e-mail não saiu para todos.", envioId);
        }
        catch (Exception ex) when (!ct.IsCancellationRequested)
        {
            log.LogError(ex, "Pacote da contabilidade {Id} falhou", envioId);
            var e = await db.EnviosContabilidade.FirstOrDefaultAsync(x => x.Id == envioId, CancellationToken.None);
            if (e is not null) { e.Falhar(ex is DomainException d ? d.Message : "Erro ao gerar o pacote: " + ex.Message); await db.SaveChangesAsync(CancellationToken.None); }
        }
    }
}
