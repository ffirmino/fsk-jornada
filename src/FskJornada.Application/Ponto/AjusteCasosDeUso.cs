using System.Security.Cryptography;
using FskJornada.Application.Abstracoes;
using FskJornada.Application.Comum;
using FskJornada.Domain.Comum;
using FskJornada.Domain.Core;
using FskJornada.Domain.Ponto;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;

namespace FskJornada.Application.Ponto;

public sealed record SolicitarAjuste(
    DateOnly Data, TipoAjuste Tipo, Guid MotivoId, string Justificativa, Guid? ColaboradorId = null,
    Guid? MarcacaoId = null, DateTime? DataHora = null, TimeOnly? AbonoInicio = null, TimeOnly? AbonoFim = null);

public sealed record AnexoDto(string Nome, string Tipo, long Tamanho);

public sealed record AjusteDto(
    Guid Id, Guid ColaboradorId, string Colaborador, string? Equipe, DateOnly Data, TipoAjuste Tipo, string Detalhe,
    Guid? MarcacaoId, DateTime? DataHora, TimeOnly? AbonoInicio, TimeOnly? AbonoFim,
    Guid MotivoId, string Motivo, bool MotivoExigeAnexo, string Justificativa, StatusAjuste Status,
    string SolicitadoPor, DateTimeOffset SolicitadoEm, string? DecididoPor, DateTimeOffset? DecididoEm, string? Comentario,
    DateTimeOffset? HomologadoEm, AnexoDto? Anexo,
    bool PodeCancelar, bool PodeAprovar, bool PodeHomologar, bool PodeAnexar);

public sealed record EventoDto(AcaoAjuste Acao, StatusAjuste? De, StatusAjuste Para, string Usuario, string Perfil, string? Comentario, DateTimeOffset Em);

public sealed record AjusteDetalheDto(AjusteDto Ajuste, IReadOnlyList<EventoDto> Historico);

public sealed record ResultadoLote(Guid Id, bool Ok, string? Erro, string? Codigo);

public sealed record MotivoAjusteDto(Guid Id, string Descricao, bool Incluir, bool Desconsiderar, bool Abonar, bool ExigeAnexo, bool Ativo);

public sealed record SalvarMotivoAjuste(string Descricao, bool Incluir, bool Desconsiderar, bool Abonar, bool ExigeAnexo);

/// <summary>Caixa de entrada pedida na listagem.</summary>
public enum CaixaAjustes { Meus = 1, Aprovar = 2, Homologar = 3, Todos = 4 }

/// <summary>
/// Workflow de ajustes: Operador solicita → Coordenador aprova → RH homologa.
/// Ninguém aprova o próprio ajuste. RH lançando para outra pessoa já nasce homologado.
/// Período em fechamento bloqueia novas solicitações (menos as do RH); período fechado bloqueia tudo.
/// </summary>
public sealed class AjusteCasosDeUso(
    IJornadaDbContext db, IContextoExecucao contexto, IRelogio relogio, EscopoColaboradores escopo, EspelhoCasosDeUso espelho,
    IArmazenamentoArquivos arquivos, IEnviadorEmail email, IConfiguracaoPortal portal, ILogger<AjusteCasosDeUso> log)
{
    public async Task<AjusteDto> SolicitarAsync(SolicitarAjuste cmd, Acesso acesso, CancellationToken ct)
    {
        var proprio = await escopo.ColaboradorDoUsuarioAsync(ct);
        var alvo = cmd.ColaboradorId ?? proprio
                   ?? throw new DomainException("Seu usuário não está ligado a um colaborador. Peça ao RH para fazer o vínculo.", "sem_colaborador");
        var lancamentoRh = alvo != proprio;
        if (lancamentoRh && !(acesso.PodeHomologar && await escopo.GereAsync(alvo, acesso.Escopo, ct)))
            throw new AcessoNegadoException("Só o RH lança ajuste para outra pessoa. Peça para o colaborador solicitar.", "sem_permissao", 403);

        var faixa = await espelho.FaixaAsync(null, ct);
        var colaborador = await db.Colaboradores.AsNoTracking().FirstOrDefaultAsync(c => c.Id == alvo, ct)
                          ?? throw new DomainException("Colaborador não encontrado.", "nao_encontrado");
        if (cmd.Data < colaborador.DataAdmissao || (colaborador.DataDesligamento is { } dd && cmd.Data > dd))
            throw new DomainException("A data está fora do vínculo do colaborador.", "ajuste_fora_do_vinculo");

        var periodo = await PeriodoDaDataAsync(cmd.Data, faixa.Tenant, ct);
        if (periodo is { Status: StatusPeriodo.Fechado })
            throw new DomainException("O período desta data está fechado.", "periodo_fechado");
        if (periodo is { Status: StatusPeriodo.EmFechamento } && !lancamentoRh)
            throw new DomainException("O período desta data está em fechamento: fale com o RH.", "periodo_em_fechamento");

        var motivo = await db.MotivosAjuste.FirstOrDefaultAsync(m => m.Id == cmd.MotivoId, ct)
                     ?? throw new DomainException("Motivo não encontrado.", "motivo_nao_encontrado");

        if (cmd.Tipo == TipoAjuste.Incluir && cmd.DataHora is { } dh)
        {
            var agoraLocal = TimeZoneInfo.ConvertTimeFromUtc(relogio.Agora.UtcDateTime, faixa.Fuso);
            if (dh > agoraLocal) throw new DomainException("A marcação proposta está no futuro.", "ajuste_futuro");
        }
        if (cmd.Tipo == TipoAjuste.Desconsiderar)
            await ValidarDesconsideracaoAsync(alvo, cmd, faixa.Fuso, ct);

        var ajuste = Ajuste.Criar(alvo, cmd.Data, cmd.Tipo, motivo, cmd.Justificativa, acesso.Ator(escopo.UsuarioId, contexto.Ip),
            relogio.Agora, faixa.Hoje, lancamentoRh && acesso.PodeHomologar,
            cmd.MarcacaoId, cmd.DataHora, cmd.AbonoInicio, cmd.AbonoFim);
        db.Ajustes.Add(ajuste);
        await db.SaveChangesAsync(ct);

        if (ajuste.Status == StatusAjuste.PendenteGestor)
            await AvisarGestoresAsync(ajuste, colaborador, faixa.Tenant, ct);
        return (await MontarAsync([ajuste], acesso, ct))[0];
    }

    public async Task<IReadOnlyList<AjusteDto>> ListarAsync(CaixaAjustes caixa, StatusAjuste? status, string? competencia, Guid? colaboradorId,
                                                          Acesso acesso, CancellationToken ct)
    {
        var proprio = await escopo.ColaboradorDoUsuarioAsync(ct);
        var usuario = escopo.UsuarioId;
        var q = db.Ajustes.AsNoTracking();

        switch (caixa)
        {
            case CaixaAjustes.Meus:
                q = q.Where(a => a.SolicitadoPor == usuario || (proprio != null && a.ColaboradorId == proprio));
                break;
            case CaixaAjustes.Aprovar:
                if (!acesso.PodeAprovar) throw SemPermissao();
                q = q.Where(a => a.Status == StatusAjuste.PendenteGestor && a.ColaboradorId != proprio);
                if (acesso.Escopo != EscopoEspelho.Todos)
                {
                    var visiveis = await escopo.VisiveisAsync(ct);
                    q = q.Where(a => visiveis.Contains(a.ColaboradorId));
                }
                break;
            case CaixaAjustes.Homologar:
                if (!acesso.PodeHomologar) throw SemPermissao();
                q = q.Where(a => a.Status == StatusAjuste.Aprovado && a.ColaboradorId != proprio);
                break;
            default:
                if (acesso.Escopo == EscopoEspelho.Proprio) throw SemPermissao();
                if (acesso.Escopo == EscopoEspelho.Equipe)
                {
                    var visiveis = await escopo.VisiveisAsync(ct);
                    q = q.Where(a => visiveis.Contains(a.ColaboradorId) || a.ColaboradorId == proprio);
                }
                break;
        }

        if (status is { } s) q = q.Where(a => a.Status == s);
        if (colaboradorId is { } cid) q = q.Where(a => a.ColaboradorId == cid);
        if (!string.IsNullOrWhiteSpace(competencia))
        {
            var f = await espelho.FaixaAsync(competencia, ct);
            q = q.Where(a => a.DataReferencia >= f.De && a.DataReferencia <= f.Ate);
        }

        var lista = await q.OrderByDescending(a => a.SolicitadoEm).Take(500).ToListAsync(ct);
        return await MontarAsync(lista, acesso, ct);
    }

    public async Task<AjusteDetalheDto> ObterAsync(Guid id, Acesso acesso, CancellationToken ct)
    {
        var a = await db.Ajustes.AsNoTracking().Include(x => x.Eventos).FirstOrDefaultAsync(x => x.Id == id, ct) ?? throw NaoEncontrado();
        await GarantirLeituraAsync(a, acesso, ct);
        var ids = a.Eventos.Select(e => e.UsuarioId).Distinct().ToList();
        var nomes = await db.Usuarios.AsNoTracking().Where(u => ids.Contains(u.Id)).ToDictionaryAsync(u => u.Id, u => u.Nome, ct);
        var historico = a.Eventos.OrderBy(e => e.Em).ThenBy(e => e.Id)
            .Select(e => new EventoDto(e.Acao, e.DeStatus, e.ParaStatus, nomes.GetValueOrDefault(e.UsuarioId, "—"), e.Perfil, e.Comentario, e.Em))
            .ToList();
        return new AjusteDetalheDto((await MontarAsync([a], acesso, ct))[0], historico);
    }

    public Task<AjusteDto> CancelarAsync(Guid id, Acesso acesso, CancellationToken ct) =>
        DecidirAsync(id, acesso, (a, ator, _) => a.Cancelar(ator, relogio.Agora), exigeGestao: false, ct);

    public Task<AjusteDto> AprovarAsync(Guid id, string? comentario, Acesso acesso, CancellationToken ct)
    {
        if (!acesso.PodeAprovar) throw SemPermissao();
        return DecidirAsync(id, acesso, (a, ator, motivo) =>
            a.Aprovar(ator, comentario, relogio.Agora, homologarJunto: acesso.PodeHomologar, motivoExigeAnexo: motivo.ExigeAnexo), true, ct);
    }

    public Task<AjusteDto> RejeitarAsync(Guid id, string? comentario, Acesso acesso, CancellationToken ct)
    {
        if (!acesso.PodeAprovar) throw SemPermissao();
        return DecidirAsync(id, acesso, (a, ator, _) => a.Rejeitar(ator, comentario, relogio.Agora), true, ct);
    }

    public Task<AjusteDto> HomologarAsync(Guid id, string? comentario, Acesso acesso, CancellationToken ct)
    {
        if (!acesso.PodeHomologar) throw SemPermissao();
        return DecidirAsync(id, acesso, (a, ator, _) => a.Homologar(ator, comentario, relogio.Agora), true, ct);
    }

    /// <summary>Aprovar ou homologar vários de uma vez; cada item responde por si.</summary>
    public async Task<IReadOnlyList<ResultadoLote>> LoteAsync(IReadOnlyList<Guid> ids, bool homologar, string? comentario, Acesso acesso, CancellationToken ct)
    {
        if (ids.Count is 0 or > 200) throw new DomainException("Envie de 1 a 200 ajustes.", "lote_invalido");
        var resultado = new List<ResultadoLote>(ids.Count);
        foreach (var id in ids.Distinct())
        {
            try
            {
                if (homologar) await HomologarAsync(id, comentario, acesso, ct);
                else await AprovarAsync(id, comentario, acesso, ct);
                resultado.Add(new ResultadoLote(id, true, null, null));
            }
            catch (Exception e) when (e is DomainException or AcessoNegadoException or DbUpdateConcurrencyException)
            {
                (db as DbContext)?.ChangeTracker.Clear();
                var (msg, cod) = e switch
                {
                    DomainException d => (d.Message, d.Codigo),
                    AcessoNegadoException a => (a.Message, a.Codigo),
                    _ => ("Outra pessoa decidiu este ajuste ao mesmo tempo.", "conflito_concorrencia"),
                };
                resultado.Add(new ResultadoLote(id, false, msg, cod));
            }
        }
        return resultado;
    }

    public async Task<AjusteDto> AnexarAsync(Guid id, Stream conteudo, string nome, long tamanho, Acesso acesso, CancellationToken ct)
    {
        var a = await db.Ajustes.FirstOrDefaultAsync(x => x.Id == id, ct) ?? throw NaoEncontrado();
        await GarantirLeituraAsync(a, acesso, ct);
        if (tamanho is <= 0 or > Ajuste.TamanhoMaximoAnexo) throw new DomainException("O anexo precisa ter até 5 MB.", "anexo_tamanho");

        using var memoria = new MemoryStream();
        await conteudo.CopyToAsync(memoria, ct);
        var bytes = memoria.ToArray();
        var (tipo, extensao) = TipoDoArquivo(bytes)
            ?? throw new DomainException("Envie PDF, JPG ou PNG.", "anexo_tipo");
        var hash = Convert.ToHexStringLower(SHA256.HashData(bytes));
        var caminho = $"{a.TenantId:N}/{a.DataReferencia:yyyy-MM}/{a.Id:N}-{hash[..8]}{extensao}";

        // Valida a regra antes de gravar o arquivo.
        var podeTodos = acesso.PodeHomologar && await escopo.GereAsync(a.ColaboradorId, acesso.Escopo, ct);
        a.Anexar(acesso.Ator(escopo.UsuarioId, contexto.Ip), nome, tipo, bytes.Length, caminho, hash, relogio.Agora, podeTodos);
        await arquivos.SalvarAsync(caminho, new MemoryStream(bytes), ct);
        await db.SaveChangesAsync(ct);
        return (await MontarAsync([a], acesso, ct))[0];
    }

    public async Task<(Stream Conteudo, string Tipo, string Nome)> BaixarAnexoAsync(Guid id, Acesso acesso, CancellationToken ct)
    {
        var a = await db.Ajustes.AsNoTracking().FirstOrDefaultAsync(x => x.Id == id, ct) ?? throw NaoEncontrado();
        await GarantirLeituraAsync(a, acesso, ct);
        if (a.AnexoCaminho is null) throw new DomainException("Este ajuste não tem anexo.", "sem_anexo");
        var s = await arquivos.AbrirAsync(a.AnexoCaminho, ct) ?? throw new DomainException("Arquivo do anexo não encontrado.", "anexo_sumiu");
        return (s, a.AnexoTipo ?? "application/octet-stream", a.AnexoNome ?? "anexo");
    }

    // ---------- Motivos ----------

    public async Task<IReadOnlyList<MotivoAjusteDto>> MotivosAsync(bool incluirInativos, CancellationToken ct)
    {
        await GarantirMotivosPadraoAsync(ct);
        var q = db.MotivosAjuste.AsNoTracking();
        if (!incluirInativos) q = q.Where(m => m.Ativo);
        return (await q.OrderBy(m => m.Descricao).ToListAsync(ct)).Select(Dto).ToList();
    }

    public async Task<MotivoAjusteDto> SalvarMotivoAsync(Guid? id, SalvarMotivoAjuste cmd, CancellationToken ct)
    {
        var tipos = (cmd.Incluir ? TiposAjuste.Incluir : 0) | (cmd.Desconsiderar ? TiposAjuste.Desconsiderar : 0) | (cmd.Abonar ? TiposAjuste.Abonar : 0);
        MotivoAjuste m;
        if (id is { } mid)
        {
            m = await db.MotivosAjuste.FirstOrDefaultAsync(x => x.Id == mid, ct) ?? throw NaoEncontrado("Motivo");
            m.Atualizar(cmd.Descricao, tipos, cmd.ExigeAnexo);
        }
        else
        {
            m = new MotivoAjuste(cmd.Descricao, tipos, cmd.ExigeAnexo);
            db.MotivosAjuste.Add(m);
        }
        await db.SaveChangesAsync(ct);
        return Dto(m);
    }

    public async Task<MotivoAjusteDto> AtivarMotivoAsync(Guid id, bool ativo, CancellationToken ct)
    {
        var m = await db.MotivosAjuste.FirstOrDefaultAsync(x => x.Id == id, ct) ?? throw NaoEncontrado("Motivo");
        m.DefinirAtivo(ativo);
        await db.SaveChangesAsync(ct);
        return Dto(m);
    }

    /// <summary>Empresa sem nenhum motivo (criada depois da migration) ganha os padrões na primeira consulta.</summary>
    internal async Task GarantirMotivosPadraoAsync(CancellationToken ct)
    {
        if (await db.MotivosAjuste.AnyAsync(ct)) return;
        db.MotivosAjuste.AddRange(MotivoAjuste.Padrao());
        await db.SaveChangesAsync(ct);
    }

    private static MotivoAjusteDto Dto(MotivoAjuste m) => new(m.Id, m.Descricao, m.Permite(TipoAjuste.Incluir), m.Permite(TipoAjuste.Desconsiderar),
        m.Permite(TipoAjuste.Abonar), m.ExigeAnexo, m.Ativo);

    // ---------- Núcleo ----------

    private async Task<AjusteDto> DecidirAsync(Guid id, Acesso acesso, Action<Ajuste, Ator, MotivoAjuste> acao, bool exigeGestao, CancellationToken ct)
    {
        var a = await db.Ajustes.Include(x => x.Eventos).FirstOrDefaultAsync(x => x.Id == id, ct) ?? throw NaoEncontrado();
        if (exigeGestao)
        {
            if (await escopo.ColaboradorDoUsuarioAsync(ct) == a.ColaboradorId || a.SolicitadoPor == escopo.UsuarioId)
                throw new AcessoNegadoException("Ninguém aprova o próprio ajuste.", "ajuste_proprio", 403);
            if (!await escopo.GereAsync(a.ColaboradorId, acesso.Escopo, ct))
                throw new AcessoNegadoException("Este colaborador não está nas suas equipes.", "sem_permissao", 403);
        }

        var tenant = await TenantAsync(ct);
        var periodo = await PeriodoDaDataAsync(a.DataReferencia, tenant, ct);
        if (periodo is { Status: StatusPeriodo.Fechado })
            throw new DomainException("O período deste ajuste está fechado.", "periodo_fechado");

        var motivo = await db.MotivosAjuste.AsNoTracking().FirstAsync(m => m.Id == a.MotivoId, ct);
        var antes = a.Status;
        acao(a, acesso.Ator(escopo.UsuarioId, contexto.Ip), motivo);
        await db.SaveChangesAsync(ct); // xmin: dois cliques ao mesmo tempo → 409 no segundo

        if (antes == StatusAjuste.PendenteGestor && a.Status is StatusAjuste.Aprovado or StatusAjuste.Homologado or StatusAjuste.Rejeitado)
            await AvisarColaboradorAsync(a, tenant, ct);
        return (await MontarAsync([a], acesso, ct))[0];
    }

    private async Task ValidarDesconsideracaoAsync(Guid alvo, SolicitarAjuste cmd, TimeZoneInfo fuso, CancellationToken ct)
    {
        var mid = cmd.MarcacaoId ?? throw new DomainException("Escolha a marcação a desconsiderar.", "ajuste_sem_marcacao");
        var m = await db.Marcacoes.AsNoTracking().FirstOrDefaultAsync(x => x.Id == mid && x.ColaboradorId == alvo, ct)
                ?? throw new DomainException("Marcação não encontrada para este colaborador.", "marcacao_nao_encontrada");
        var dia = DateOnly.FromDateTime(m.DataHoraLocal);
        if (dia < cmd.Data || dia > cmd.Data.AddDays(1))
            throw new DomainException("A marcação não é deste dia.", "marcacao_outro_dia");
        if (await db.Ajustes.AnyAsync(a => a.MarcacaoId == mid && a.Tipo == TipoAjuste.Desconsiderar
                && a.Status != StatusAjuste.Rejeitado && a.Status != StatusAjuste.Cancelado, ct))
            throw new DomainException("Já existe um ajuste para desconsiderar esta marcação.", "ajuste_duplicado");
    }

    private async Task GarantirLeituraAsync(Ajuste a, Acesso acesso, CancellationToken ct)
    {
        if (a.SolicitadoPor == escopo.UsuarioId) return;
        await escopo.GarantirAcessoAsync(a.ColaboradorId, acesso.Escopo, ct);
    }

    private async Task<List<AjusteDto>> MontarAsync(IReadOnlyList<Ajuste> ajustes, Acesso acesso, CancellationToken ct)
    {
        if (ajustes.Count == 0) return [];
        var proprio = await escopo.ColaboradorDoUsuarioAsync(ct);
        var usuario = escopo.UsuarioId;
        var colabIds = ajustes.Select(a => a.ColaboradorId).Distinct().ToList();
        var colaboradores = await db.Colaboradores.AsNoTracking().Where(c => colabIds.Contains(c.Id))
            .Select(c => new { c.Id, c.Nome, c.EquipeId }).ToDictionaryAsync(c => c.Id, ct);
        var equipes = await db.Equipes.AsNoTracking().ToDictionaryAsync(e => e.Id, e => e.Nome, ct);
        var motivos = await db.MotivosAjuste.AsNoTracking().ToDictionaryAsync(m => m.Id, ct);
        var usuarioIds = ajustes.SelectMany(a => new[] { a.SolicitadoPor, a.DecididoPor ?? Guid.Empty }).Distinct().ToList();
        var nomes = await db.Usuarios.AsNoTracking().Where(u => usuarioIds.Contains(u.Id)).ToDictionaryAsync(u => u.Id, u => u.Nome, ct);
        var marcIds = ajustes.Where(a => a.MarcacaoId != null).Select(a => a.MarcacaoId!.Value).ToList();
        var horas = (await db.Marcacoes.AsNoTracking().Where(m => marcIds.Contains(m.Id)).ToListAsync(ct)).ToDictionary(m => m.Id, m => m.DataHoraLocal);

        var gere = new Dictionary<Guid, bool>();
        foreach (var id in colabIds) gere[id] = await escopo.GereAsync(id, acesso.Escopo, ct);

        return ajustes.Select(a =>
        {
            var c = colaboradores.GetValueOrDefault(a.ColaboradorId);
            var motivo = motivos.GetValueOrDefault(a.MotivoId);
            var hora = a.MarcacaoId is { } mid && horas.TryGetValue(mid, out var h) ? h : (DateTime?)null;
            var outro = a.ColaboradorId != proprio && a.SolicitadoPor != usuario;
            return new AjusteDto(a.Id, a.ColaboradorId, c?.Nome ?? "—", c?.EquipeId is { } e ? equipes.GetValueOrDefault(e) : null,
                a.DataReferencia, a.Tipo, EspelhoCasosDeUso.Detalhe(a, hora), a.MarcacaoId, a.DataHoraProposta ?? hora, a.AbonoInicio, a.AbonoFim,
                a.MotivoId, motivo?.Descricao ?? "—", motivo?.ExigeAnexo ?? false, a.Justificativa, a.Status,
                nomes.GetValueOrDefault(a.SolicitadoPor, "—"), a.SolicitadoEm,
                a.DecididoPor is { } dp ? nomes.GetValueOrDefault(dp, "—") : null, a.DecididoEm, a.ComentarioDecisao, a.HomologadoEm,
                a.AnexoNome is null ? null : new AnexoDto(a.AnexoNome, a.AnexoTipo ?? "", a.AnexoTamanho ?? 0),
                PodeCancelar: a.SolicitadoPor == usuario && a.Status == StatusAjuste.PendenteGestor,
                PodeAprovar: acesso.PodeAprovar && outro && gere[a.ColaboradorId] && a.Status == StatusAjuste.PendenteGestor,
                PodeHomologar: acesso.PodeHomologar && outro && gere[a.ColaboradorId] && a.Status == StatusAjuste.Aprovado,
                PodeAnexar: (a.SolicitadoPor == usuario || (acesso.PodeHomologar && gere[a.ColaboradorId]))
                            && a.Status is StatusAjuste.PendenteGestor or StatusAjuste.Aprovado or StatusAjuste.Homologado);
        }).ToList();
    }

    /// <summary>Período já materializado para a data (null = aberto).</summary>
    internal async Task<PeriodoApuracao?> PeriodoDaDataAsync(DateOnly data, Tenant tenant, CancellationToken ct)
    {
        var comp = PeriodoApuracao.CompetenciaDe(data, tenant.DiaInicioPeriodo);
        return await db.Periodos.AsNoTracking().FirstOrDefaultAsync(p => p.Competencia == comp, ct);
    }

    private async Task<Tenant> TenantAsync(CancellationToken ct)
    {
        var id = contexto.TenantId ?? throw new TenantNaoInformadoException();
        return await db.Tenants.AsNoTracking().FirstAsync(t => t.Id == id, ct);
    }

    /// <summary>Reconhece o arquivo pelos primeiros bytes, não pela extensão.</summary>
    internal static (string Tipo, string Extensao)? TipoDoArquivo(byte[] b) =>
        b.Length > 4 && b[0] == 0x25 && b[1] == 0x50 && b[2] == 0x44 && b[3] == 0x46 ? ("application/pdf", ".pdf")
        : b.Length > 3 && b[0] == 0xFF && b[1] == 0xD8 && b[2] == 0xFF ? ("image/jpeg", ".jpg")
        : b.Length > 8 && b[0] == 0x89 && b[1] == 0x50 && b[2] == 0x4E && b[3] == 0x47 ? ("image/png", ".png")
        : null;

    // ---------- Avisos por e-mail (melhor esforço: falha no envio não desfaz o ajuste) ----------

    /// <summary>Gestor da equipe do colaborador; se for ele mesmo (ou não houver), sobe para a equipe pai; sem ninguém, o RH.</summary>
    private async Task AvisarGestoresAsync(Ajuste a, Colaborador c, Tenant tenant, CancellationToken ct)
    {
        var usuarios = await AprovadoresAsync(c, ct);
        var link = $"{portal.UrlBase.TrimEnd('/')}/ajustes?caixa=aprovar";
        foreach (var u in usuarios)
            await EnviarAsync(new MensagemEmail(u.Email, u.Nome, $"Ajuste de ponto para aprovar — {c.Nome}",
                ModeloEmail.Moldura(tenant, $"""
                    <p>Olá, {ModeloEmail.H(u.Nome)}!</p>
                    <p><b>{ModeloEmail.H(c.Nome)}</b> pediu um ajuste de ponto para {a.DataReferencia:dd/MM/yyyy}:</p>
                    <p style="background:#f3f6f5;border-radius:12px;padding:12px 16px">{ModeloEmail.H(EspelhoCasosDeUso.Detalhe(a, null))}<br>
                    <i>{ModeloEmail.H(a.Justificativa)}</i></p>
                    {ModeloEmail.Botao(tenant, link, "Ver ajustes para aprovar")}
                    """),
                $"{c.Nome} pediu um ajuste de ponto para {a.DataReferencia:dd/MM/yyyy}: {a.Justificativa}. Aprove em {link}"), ct);
    }

    /// <summary>Quem aprova os ajustes do colaborador: o gestor da equipe dele; se for ele mesmo (ou não houver),
    /// sobe para a equipe pai; sem ninguém, os usuários com perfil RH.</summary>
    internal async Task<List<Usuario>> AprovadoresAsync(Colaborador c, CancellationToken ct)
    {
        var equipes = await db.Equipes.AsNoTracking().Select(e => new { e.Id, e.EquipePaiId, e.GestorColaboradorId }).ToListAsync(ct);
        Guid? gestor = null;
        var atual = c.EquipeId;
        var visitadas = new HashSet<Guid>();
        while (atual is { } eid && visitadas.Add(eid) && gestor is null)
        {
            var e = equipes.FirstOrDefault(x => x.Id == eid);
            if (e is null) break;
            if (e.GestorColaboradorId is { } g && g != c.Id) gestor = g;
            atual = e.EquipePaiId;
        }

        var vinculos = await db.UsuariosTenants.AsNoTracking().Where(v => v.Ativo).ToListAsync(ct);
        var destinos = gestor is { } gid
            ? vinculos.Where(v => v.ColaboradorId == gid).Select(v => v.UsuarioId).ToList()
            : vinculos.Where(v => v.Perfis.Contains(Perfil.RH) && v.ColaboradorId != c.Id).Select(v => v.UsuarioId).ToList();
        return await db.Usuarios.AsNoTracking().Where(u => destinos.Contains(u.Id) && u.Ativo).ToListAsync(ct);
    }

    private async Task AvisarColaboradorAsync(Ajuste a, Tenant tenant, CancellationToken ct)
    {
        var usuarioId = await db.UsuariosTenants.AsNoTracking().Where(v => v.ColaboradorId == a.ColaboradorId && v.Ativo)
            .Select(v => (Guid?)v.UsuarioId).FirstOrDefaultAsync(ct) ?? a.SolicitadoPor;
        var u = await db.Usuarios.AsNoTracking().FirstOrDefaultAsync(x => x.Id == usuarioId && x.Ativo, ct);
        if (u is null) return;
        var aprovado = a.Status != StatusAjuste.Rejeitado;
        var link = $"{portal.UrlBase.TrimEnd('/')}/espelho";
        var comentario = a.ComentarioDecisao is { } c ? $"<p><i>“{ModeloEmail.H(c)}”</i></p>" : "";
        await EnviarAsync(new MensagemEmail(u.Email, u.Nome,
            aprovado ? $"Ajuste de {a.DataReferencia:dd/MM} aprovado" : $"Ajuste de {a.DataReferencia:dd/MM} rejeitado",
            ModeloEmail.Moldura(tenant, $"""
                <p>Olá, {ModeloEmail.H(u.Nome)}!</p>
                <p>Seu ajuste de {a.DataReferencia:dd/MM/yyyy} ({ModeloEmail.H(EspelhoCasosDeUso.Detalhe(a, null))}) foi <b>{(aprovado ? "aprovado" : "rejeitado")}</b>.</p>
                {comentario}
                {ModeloEmail.Botao(tenant, link, "Abrir meu espelho")}
                """),
            $"Seu ajuste de {a.DataReferencia:dd/MM/yyyy} foi {(aprovado ? "aprovado" : "rejeitado")}. {a.ComentarioDecisao}"), ct);
    }

    private async Task EnviarAsync(MensagemEmail m, CancellationToken ct)
    {
        try { await email.EnviarAsync(m, ct); }
        catch (Exception e) when (!ct.IsCancellationRequested) { log.LogWarning(e, "Falha ao enviar aviso de ajuste para {Para}", m.Para); }
    }

    private static AcessoNegadoException SemPermissao() => new("Seu perfil não tem acesso a esta caixa.", "sem_permissao", 403);
    private static DomainException NaoEncontrado(string o = "Ajuste") => new($"{o} não encontrado.", "nao_encontrado");
}
