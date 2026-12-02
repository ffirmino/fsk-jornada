using System.Security.Cryptography;
using System.Text.Json;
using FskJornada.Application.Abstracoes;
using FskJornada.Application.Comum;
using FskJornada.Domain.Comum;
using FskJornada.Domain.Core;
using FskJornada.Domain.Ponto;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;

namespace FskJornada.Application.Ponto;

public sealed record EnviarAtestado(
    TipoAtestado Tipo, DateOnly Inicio, DateOnly Fim, TimeOnly? HoraInicio, TimeOnly? HoraFim,
    string? MedicoNome, string? Crm, string? Observacao, Guid? ColaboradorId = null);

/// <summary>O que a IA leu e o que a comparação apontou. Guardado em JSON no atestado.</summary>
public sealed record AnaliseIaDto(ExtracaoAtestado? Lido, IReadOnlyList<AlertaAtestado> Alertas, string Resumo, string? Erro);

public sealed record AtestadoDto(
    Guid Id, Guid ColaboradorId, string Colaborador, TipoAtestado Tipo, DateOnly Inicio, DateOnly Fim, int Dias,
    TimeOnly? HoraInicio, TimeOnly? HoraFim, string? MedicoNome, string? Crm, string? Observacao,
    AnexoDto Arquivo, StatusAtestado Status, string EnviadoPor, DateTimeOffset EnviadoEm,
    string? DecididoPor, DateTimeOffset? DecididoEm, string? MotivoDecisao,
    ResultadoIa ResultadoIa, AnaliseIaDto? Analise, string? ModeloIa, DateTimeOffset? AvaliadoEm,
    bool PodeCancelar, bool PodeDecidir);

public sealed record ConfiguracaoAtestadosDto(bool ValidarComIa, bool IaDisponivel, string? Modelo);

/// <summary>Caixa da listagem: os meus atestados, ou (RH) os pendentes / todos.</summary>
public enum CaixaAtestados { Meus = 1, Pendentes = 2, Todos = 3 }

/// <summary>
/// Atestado médico enviado pelo portal (ou pelo app). Dado de saúde (LGPD, art. 11): só o próprio colaborador e o RH
/// enxergam — coordenador não. A IA só lê o documento; quem aceita ou recusa é o RH. Aceito, vira abono homologado
/// em cada dia do afastamento (ou nas horas do comparecimento), com o mesmo arquivo anexado.
/// </summary>
public sealed class AtestadoCasosDeUso(
    IJornadaDbContext db, IContextoExecucao contexto, IRelogio relogio, EscopoColaboradores escopo, EspelhoCasosDeUso espelho,
    AjusteCasosDeUso ajustes, IArmazenamentoArquivos arquivos, IEnviadorEmail email, IConfiguracaoPortal portal,
    IExtratorAtestado extrator, IFilaAvaliacaoAtestado fila, ILogger<AtestadoCasosDeUso> log)
{
    public const string MotivoAtestado = "Atestado médico";
    public const string MotivoComparecimento = "Declaração de comparecimento";

    internal static readonly JsonSerializerOptions Json = EspelhoCasosDeUso.Json;

    public async Task<AtestadoDto> EnviarAsync(EnviarAtestado cmd, Stream conteudo, string nome, long tamanho, Acesso acesso, CancellationToken ct)
    {
        var proprio = await escopo.ColaboradorDoUsuarioAsync(ct);
        var alvo = cmd.ColaboradorId ?? proprio
                   ?? throw new DomainException("Seu usuário não está ligado a um colaborador. Peça ao RH para fazer o vínculo.", "sem_colaborador");
        if (alvo != proprio && !await RhDeAsync(alvo, acesso, ct))
            throw new AcessoNegadoException("Só o RH envia atestado em nome de outra pessoa.", "sem_permissao", 403);

        var faixa = await espelho.FaixaAsync(null, ct);
        var colaborador = await db.Colaboradores.AsNoTracking().FirstOrDefaultAsync(c => c.Id == alvo, ct)
                          ?? throw new DomainException("Colaborador não encontrado.", "nao_encontrado");
        if (cmd.Inicio < colaborador.DataAdmissao || (colaborador.DataDesligamento is { } dd && cmd.Inicio > dd))
            throw new DomainException("O atestado começa fora do vínculo do colaborador.", "atestado_fora_do_vinculo");
        if (tamanho is <= 0 or > Atestado.TamanhoMaximoArquivo) throw new DomainException("O arquivo precisa ter até 5 MB.", "anexo_tamanho");

        using var memoria = new MemoryStream();
        await conteudo.CopyToAsync(memoria, ct);
        var bytes = memoria.ToArray();
        var (tipo, extensao) = AjusteCasosDeUso.TipoDoArquivo(bytes) ?? throw new DomainException("Envie PDF, JPG ou PNG.", "anexo_tipo");
        var hash = Convert.ToHexStringLower(SHA256.HashData(bytes));

        if (await db.Atestados.AnyAsync(a => a.ColaboradorId == alvo && a.ArquivoHash == hash
                && (a.Status == StatusAtestado.Pendente || a.Status == StatusAtestado.Aceito), ct))
            throw new DomainException("Este mesmo arquivo já foi enviado.", "atestado_duplicado");
        if (await db.Atestados.AnyAsync(a => a.ColaboradorId == alvo && a.Tipo == TipoAtestado.Afastamento && cmd.Tipo == TipoAtestado.Afastamento
                && (a.Status == StatusAtestado.Pendente || a.Status == StatusAtestado.Aceito)
                && a.Inicio <= cmd.Fim && a.Fim >= cmd.Inicio, ct))
            throw new DomainException("Já existe um atestado de afastamento para parte destes dias.", "atestado_sobreposto");

        var periodo = await ajustes.PeriodoDaDataAsync(cmd.Inicio, faixa.Tenant, ct);
        if (periodo is { Status: StatusPeriodo.Fechado } && alvo == proprio)
            throw new DomainException("O período destes dias já foi fechado: fale com o RH.", "periodo_fechado");

        var caminho = $"{faixa.Tenant.Id:N}/atestados/{cmd.Inicio:yyyy-MM}/{Guid.NewGuid():N}-{hash[..8]}{extensao}";
        var a = Atestado.Criar(alvo, escopo.UsuarioId, cmd.Tipo, cmd.Inicio, cmd.Fim, cmd.HoraInicio, cmd.HoraFim,
            cmd.MedicoNome, cmd.Crm, cmd.Observacao, nome, tipo, bytes.Length, caminho, hash, relogio.Agora, faixa.Hoje);
        var avaliar = faixa.Tenant.ValidarAtestadoComIa && extrator.Disponivel;
        if (avaliar) a.IniciarAvaliacao();

        await arquivos.SalvarAsync(caminho, new MemoryStream(bytes), ct);
        db.Atestados.Add(a);
        await db.SaveChangesAsync(ct);

        await AvisarRhAsync(a, colaborador, faixa.Tenant, ct);
        if (avaliar) await fila.EnfileirarAsync(faixa.Tenant.Id, a.Id, ct);
        var dto = await UmAsync(a.Id, acesso, ct);
        return avaliar && dto.ResultadoIa == ResultadoIa.NaoAvaliado ? dto with { ResultadoIa = ResultadoIa.Avaliando } : dto;
    }

    public async Task<IReadOnlyList<AtestadoDto>> ListarAsync(CaixaAtestados caixa, StatusAtestado? status, Guid? colaboradorId,
                                                               Acesso acesso, CancellationToken ct)
    {
        IQueryable<Atestado> q = db.Atestados.AsNoTracking();
        if (caixa == CaixaAtestados.Meus)
        {
            var proprio = await escopo.ColaboradorDoUsuarioAsync(ct);
            q = q.Where(a => a.ColaboradorId == proprio || a.EnviadoPor == escopo.UsuarioId);
        }
        else
        {
            if (!acesso.PodeHomologar) throw new AcessoNegadoException("Só o RH vê os atestados da empresa.", "sem_permissao", 403);
            if (caixa == CaixaAtestados.Pendentes) q = q.Where(a => a.Status == StatusAtestado.Pendente);
        }
        if (status is { } s) q = q.Where(a => a.Status == s);
        if (colaboradorId is { } cid) q = q.Where(a => a.ColaboradorId == cid);

        var lista = await q.OrderByDescending(a => a.EnviadoEm).Take(500).ToListAsync(ct);
        if (caixa != CaixaAtestados.Meus)
        {
            var proprio = await escopo.ColaboradorDoUsuarioAsync(ct);
            var visiveis = new List<Atestado>();
            foreach (var a in lista)
                if (a.ColaboradorId == proprio || await escopo.GereAsync(a.ColaboradorId, acesso.Escopo, ct)) visiveis.Add(a);
            lista = visiveis;
        }
        return await MontarAsync(lista, acesso, ct);
    }

    public Task<AtestadoDto> ObterAsync(Guid id, Acesso acesso, CancellationToken ct) => UmAsync(id, acesso, ct);

    public async Task<(Stream Conteudo, string Tipo, string Nome)> BaixarArquivoAsync(Guid id, Acesso acesso, CancellationToken ct)
    {
        var a = await db.Atestados.AsNoTracking().FirstOrDefaultAsync(x => x.Id == id, ct) ?? throw NaoEncontrado();
        await GarantirLeituraAsync(a, acesso, ct);
        var s = await arquivos.AbrirAsync(a.ArquivoCaminho, ct) ?? throw new DomainException("Arquivo do atestado não encontrado.", "anexo_sumiu");
        return (s, a.ArquivoTipo, a.ArquivoNome);
    }

    public async Task<AtestadoDto> CancelarAsync(Guid id, Acesso acesso, CancellationToken ct)
    {
        var a = await db.Atestados.FirstOrDefaultAsync(x => x.Id == id, ct) ?? throw NaoEncontrado();
        a.Cancelar(escopo.UsuarioId);
        await db.SaveChangesAsync(ct);
        return await UmAsync(id, acesso, ct);
    }

    /// <summary>RH aceita: cria um abono homologado por dia (afastamento) ou nas horas (comparecimento), com o arquivo anexado.</summary>
    public async Task<AtestadoDto> AceitarAsync(Guid id, string? comentario, Acesso acesso, CancellationToken ct)
    {
        var a = await db.Atestados.FirstOrDefaultAsync(x => x.Id == id, ct) ?? throw NaoEncontrado();
        await GarantirDecisaoAsync(a, acesso, ct);
        var faixa = await espelho.FaixaAsync(null, ct);
        var colaborador = await db.Colaboradores.AsNoTracking().FirstAsync(c => c.Id == a.ColaboradorId, ct);

        var dias = Enumerable.Range(0, a.Dias).Select(i => a.Inicio.AddDays(i))
            .Where(d => d >= colaborador.DataAdmissao && (colaborador.DataDesligamento is not { } fim || d <= fim)).ToList();
        foreach (var comp in dias.Select(d => PeriodoApuracao.CompetenciaDe(d, faixa.Tenant.DiaInicioPeriodo)).Distinct())
            if (await db.Periodos.AsNoTracking().AnyAsync(p => p.Competencia == comp && p.Status == StatusPeriodo.Fechado, ct))
                throw new DomainException($"O período {comp:yyyy-MM} está fechado: reabra o período para aceitar este atestado.", "periodo_fechado");

        var motivo = await MotivoAsync(a.Tipo, ct);
        var ator = acesso.Ator(escopo.UsuarioId, contexto.Ip);
        var agora = relogio.Agora;
        var justificativa = $"{motivo.Descricao} enviado em {TimeZoneInfo.ConvertTime(a.EnviadoEm, faixa.Fuso):dd/MM/yyyy} " +
                            $"({(a.Tipo == TipoAtestado.Afastamento ? $"{a.Dias} dia(s)" : $"{a.HoraInicio:HH\\:mm}–{a.HoraFim:HH\\:mm}")}).";
        // Dia que já tem abono de dia inteiro vigente não ganha outro.
        var jaAbonados = (await db.Ajustes.AsNoTracking()
                .Where(x => x.ColaboradorId == a.ColaboradorId && x.Tipo == TipoAjuste.Abonar && x.AbonoInicio == null
                            && x.DataReferencia >= a.Inicio && x.DataReferencia <= a.Fim
                            && (x.Status == StatusAjuste.Aprovado || x.Status == StatusAjuste.Homologado))
                .Select(x => x.DataReferencia).ToListAsync(ct)).ToHashSet();

        foreach (var dia in dias.Where(d => !jaAbonados.Contains(d)))
        {
            var ajuste = Ajuste.Criar(a.ColaboradorId, dia, TipoAjuste.Abonar, motivo, justificativa, ator, agora, faixa.Hoje,
                lancadoPeloRh: true, abonoInicio: a.HoraInicio, abonoFim: a.HoraFim);
            ajuste.Anexar(ator, a.ArquivoNome, a.ArquivoTipo, a.ArquivoTamanho, a.ArquivoCaminho, a.ArquivoHash, agora, podeTodos: true);
            db.Ajustes.Add(ajuste);
        }
        a.Aceitar(escopo.UsuarioId, comentario, agora);
        await db.SaveChangesAsync(ct);
        await AvisarColaboradorAsync(a, faixa.Tenant, ct);
        return await UmAsync(id, acesso, ct);
    }

    public async Task<AtestadoDto> RecusarAsync(Guid id, string? motivo, Acesso acesso, CancellationToken ct)
    {
        var a = await db.Atestados.FirstOrDefaultAsync(x => x.Id == id, ct) ?? throw NaoEncontrado();
        await GarantirDecisaoAsync(a, acesso, ct);
        a.Recusar(escopo.UsuarioId, motivo ?? "", relogio.Agora);
        await db.SaveChangesAsync(ct);
        var tenant = (await espelho.FaixaAsync(null, ct)).Tenant;
        await AvisarColaboradorAsync(a, tenant, ct);
        return await UmAsync(id, acesso, ct);
    }

    /// <summary>RH pede nova leitura (ex.: a IA estava fora do ar, ou a chave foi configurada depois do envio).</summary>
    public async Task<AtestadoDto> ReavaliarAsync(Guid id, Acesso acesso, CancellationToken ct)
    {
        var a = await db.Atestados.FirstOrDefaultAsync(x => x.Id == id, ct) ?? throw NaoEncontrado();
        await GarantirDecisaoAsync(a, acesso, ct);
        if (!extrator.Disponivel)
            throw new DomainException("A leitura por IA não está configurada nesta instalação.", "ia_indisponivel");
        a.IniciarAvaliacao();
        await db.SaveChangesAsync(ct);
        await fila.EnfileirarAsync(a.TenantId, a.Id, ct);
        return await UmAsync(id, acesso, ct);
    }

    public async Task<ConfiguracaoAtestadosDto> ConfiguracaoAsync(CancellationToken ct)
    {
        var t = (await espelho.FaixaAsync(null, ct)).Tenant;
        return new(t.ValidarAtestadoComIa, extrator.Disponivel, extrator.Disponivel ? extrator.Modelo : null);
    }

    public async Task<ConfiguracaoAtestadosDto> ConfigurarAsync(bool validarComIa, CancellationToken ct)
    {
        var tenantId = contexto.TenantId ?? throw new TenantNaoInformadoException();
        var t = await db.Tenants.FirstAsync(x => x.Id == tenantId, ct);
        if (validarComIa && !extrator.Disponivel)
            throw new DomainException("A leitura por IA não está configurada nesta instalação (falta a chave da API).", "ia_indisponivel");
        t.ConfigurarAtestados(validarComIa);
        await db.SaveChangesAsync(ct);
        return new(t.ValidarAtestadoComIa, extrator.Disponivel, extrator.Disponivel ? extrator.Modelo : null);
    }

    // ---------- Apoio ----------

    private async Task<MotivoAjuste> MotivoAsync(TipoAtestado tipo, CancellationToken ct)
    {
        var descricao = tipo == TipoAtestado.Afastamento ? MotivoAtestado : MotivoComparecimento;
        await ajustes.GarantirMotivosPadraoAsync(ct); // empresa nova ainda sem a lista padrão
        var motivos = await db.MotivosAjuste.ToListAsync(ct);
        var m = motivos.FirstOrDefault(x => x.Ativo && x.Permite(TipoAjuste.Abonar)
                                            && string.Equals(x.Descricao, descricao, StringComparison.OrdinalIgnoreCase));
        if (m is not null) return m;
        // A empresa apagou/desativou o motivo padrão: recria para o abono ter um motivo coerente.
        m = new MotivoAjuste(descricao, TiposAjuste.Abonar, exigeAnexo: true);
        db.MotivosAjuste.Add(m);
        return m;
    }

    private async Task<bool> RhDeAsync(Guid colaboradorId, Acesso acesso, CancellationToken ct) =>
        acesso.PodeHomologar && await escopo.GereAsync(colaboradorId, acesso.Escopo, ct);

    private async Task GarantirLeituraAsync(Atestado a, Acesso acesso, CancellationToken ct)
    {
        if (a.EnviadoPor == escopo.UsuarioId || a.ColaboradorId == await escopo.ColaboradorDoUsuarioAsync(ct)) return;
        if (await RhDeAsync(a.ColaboradorId, acesso, ct)) return;
        throw NaoEncontrado(); // não revela que o atestado existe
    }

    private async Task GarantirDecisaoAsync(Atestado a, Acesso acesso, CancellationToken ct)
    {
        if (a.ColaboradorId == await escopo.ColaboradorDoUsuarioAsync(ct))
            throw new AcessoNegadoException("Ninguém decide o próprio atestado.", "sem_permissao", 403);
        if (!await RhDeAsync(a.ColaboradorId, acesso, ct))
            throw new AcessoNegadoException("Só o RH decide atestados.", "sem_permissao", 403);
    }

    private async Task<AtestadoDto> UmAsync(Guid id, Acesso acesso, CancellationToken ct)
    {
        var a = await db.Atestados.AsNoTracking().FirstOrDefaultAsync(x => x.Id == id, ct) ?? throw NaoEncontrado();
        await GarantirLeituraAsync(a, acesso, ct);
        return (await MontarAsync([a], acesso, ct))[0];
    }

    private async Task<List<AtestadoDto>> MontarAsync(List<Atestado> lista, Acesso acesso, CancellationToken ct)
    {
        var colabIds = lista.Select(a => a.ColaboradorId).Distinct().ToList();
        var nomes = await db.Colaboradores.AsNoTracking().Where(c => colabIds.Contains(c.Id)).ToDictionaryAsync(c => c.Id, c => c.Nome, ct);
        var userIds = lista.Select(a => a.EnviadoPor).Concat(lista.Where(a => a.DecididoPor != null).Select(a => a.DecididoPor!.Value)).Distinct().ToList();
        var usuarios = await db.Usuarios.AsNoTracking().Where(u => userIds.Contains(u.Id)).ToDictionaryAsync(u => u.Id, u => u.Nome, ct);
        var proprio = await escopo.ColaboradorDoUsuarioAsync(ct);
        var eu = escopo.UsuarioId;

        var r = new List<AtestadoDto>(lista.Count);
        foreach (var a in lista)
        {
            var rh = a.ColaboradorId != proprio && await RhDeAsync(a.ColaboradorId, acesso, ct);
            var podeDecidir = a.Status == StatusAtestado.Pendente && rh;
            r.Add(new AtestadoDto(a.Id, a.ColaboradorId, nomes.GetValueOrDefault(a.ColaboradorId, "?"), a.Tipo, a.Inicio, a.Fim, a.Dias,
                a.HoraInicio, a.HoraFim, a.MedicoNome, a.Crm, a.Observacao, new AnexoDto(a.ArquivoNome, a.ArquivoTipo, a.ArquivoTamanho),
                a.Status, usuarios.GetValueOrDefault(a.EnviadoPor, "?"), a.EnviadoEm,
                a.DecididoPor is { } d ? usuarios.GetValueOrDefault(d, "?") : null, a.DecididoEm, a.MotivoDecisao,
                // A leitura da IA é apoio ao RH: o colaborador não vê (nem aprende a contornar) os alertas.
                rh ? a.ResultadoIa : ResultadoIa.NaoAvaliado, rh ? Analise(a) : null, rh ? a.ModeloIa : null, rh ? a.AvaliadoEm : null,
                PodeCancelar: a.Status == StatusAtestado.Pendente && a.EnviadoPor == eu,
                PodeDecidir: podeDecidir));
        }
        return r;
    }

    private static AnaliseIaDto? Analise(Atestado a)
    {
        if (a.AnaliseIa is null) return null;
        try { return JsonSerializer.Deserialize<AnaliseIaDto>(a.AnaliseIa, Json); }
        catch (JsonException) { return null; }
    }

    // ---------- Avisos (melhor esforço) ----------

    private async Task AvisarRhAsync(Atestado a, Colaborador c, Tenant tenant, CancellationToken ct)
    {
        var vinculos = await db.UsuariosTenants.AsNoTracking().Where(v => v.Ativo).ToListAsync(ct);
        var ids = vinculos.Where(v => v.Perfis.Contains(Perfil.RH) && v.ColaboradorId != c.Id && v.UsuarioId != a.EnviadoPor)
            .Select(v => v.UsuarioId).ToList();
        var link = $"{portal.UrlBase.TrimEnd('/')}/atestados?caixa=pendentes";
        var periodo = Periodo(a);
        foreach (var u in await db.Usuarios.AsNoTracking().Where(u => ids.Contains(u.Id) && u.Ativo).ToListAsync(ct))
            await EnviarAsync(new MensagemEmail(u.Email, u.Nome, $"Atestado recebido — {c.Nome}",
                ModeloEmail.Moldura(tenant, $"""
                    <p>Olá, {ModeloEmail.H(u.Nome)}!</p>
                    <p><b>{ModeloEmail.H(c.Nome)}</b> enviou {(a.Tipo == TipoAtestado.Afastamento ? "um atestado médico" : "uma declaração de comparecimento")}
                    ({ModeloEmail.H(periodo)}).</p>
                    {ModeloEmail.Botao(tenant, link, "Ver atestados pendentes")}
                    """),
                $"{c.Nome} enviou um atestado ({periodo}). Veja em {link}"), ct);
    }

    private async Task AvisarColaboradorAsync(Atestado a, Tenant tenant, CancellationToken ct)
    {
        var usuarioId = await db.UsuariosTenants.AsNoTracking().Where(v => v.ColaboradorId == a.ColaboradorId && v.Ativo)
            .Select(v => (Guid?)v.UsuarioId).FirstOrDefaultAsync(ct) ?? a.EnviadoPor;
        var u = await db.Usuarios.AsNoTracking().FirstOrDefaultAsync(x => x.Id == usuarioId && x.Ativo, ct);
        if (u is null) return;
        var aceito = a.Status == StatusAtestado.Aceito;
        var periodo = Periodo(a);
        var link = $"{portal.UrlBase.TrimEnd('/')}/atestados";
        var obs = a.MotivoDecisao is { } m ? $"<p><i>“{ModeloEmail.H(m)}”</i></p>" : "";
        await EnviarAsync(new MensagemEmail(u.Email, u.Nome, aceito ? "Atestado aceito" : "Atestado recusado",
            ModeloEmail.Moldura(tenant, $"""
                <p>Olá, {ModeloEmail.H(u.Nome)}!</p>
                <p>Seu atestado ({ModeloEmail.H(periodo)}) foi <b>{(aceito ? "aceito" : "recusado")}</b> pelo RH.
                {(aceito ? "Os dias já aparecem abonados no seu espelho." : "")}</p>
                {obs}
                {ModeloEmail.Botao(tenant, link, "Ver meus atestados")}
                """),
            $"Seu atestado ({periodo}) foi {(aceito ? "aceito" : "recusado")}. {a.MotivoDecisao}"), ct);
    }

    private static string Periodo(Atestado a) => a.Tipo == TipoAtestado.Comparecimento
        ? $"{a.Inicio:dd/MM/yyyy}, {a.HoraInicio:HH\\:mm} às {a.HoraFim:HH\\:mm}"
        : a.Dias == 1 ? $"{a.Inicio:dd/MM/yyyy}" : $"{a.Inicio:dd/MM} a {a.Fim:dd/MM/yyyy}, {a.Dias} dias";

    private async Task EnviarAsync(MensagemEmail m, CancellationToken ct)
    {
        try { await email.EnviarAsync(m, ct); }
        catch (Exception e) when (!ct.IsCancellationRequested) { log.LogWarning(e, "Falha ao enviar aviso de atestado para {Para}", m.Para); }
    }

    private static DomainException NaoEncontrado() => new("Atestado não encontrado.", "nao_encontrado");
}

/// <summary>Lê o atestado com a IA e compara com o que o colaborador informou. Roda com a empresa já assumida.</summary>
public sealed class AvaliacaoAtestado(IJornadaDbContext db, IArmazenamentoArquivos arquivos, IExtratorAtestado extrator,
                                      IRelogio relogio, ILogger<AvaliacaoAtestado> log)
{
    public async Task AvaliarAsync(Guid atestadoId, CancellationToken ct)
    {
        var a = await db.Atestados.FirstOrDefaultAsync(x => x.Id == atestadoId, ct);
        if (a is null) return;
        var tenant = await db.Tenants.AsNoTracking().FirstAsync(t => t.Id == a.TenantId, ct);
        var nome = await db.Colaboradores.AsNoTracking().Where(c => c.Id == a.ColaboradorId).Select(c => c.Nome).FirstAsync(ct);
        var fuso = TimeZoneInfo.FindSystemTimeZoneById(tenant.FusoHorario);
        var hoje = DateOnly.FromDateTime(TimeZoneInfo.ConvertTimeFromUtc(relogio.Agora.UtcDateTime, fuso));

        AnaliseIaDto analise;
        ResultadoIa resultado;
        if (!extrator.Disponivel)
        {
            (resultado, analise) = (ResultadoIa.Indisponivel, new AnaliseIaDto(null, [], "Leitura por IA não configurada.", "ia_indisponivel"));
        }
        else
        {
            try
            {
                await using var s = await arquivos.AbrirAsync(a.ArquivoCaminho, ct) ?? throw new FileNotFoundException(a.ArquivoCaminho);
                using var m = new MemoryStream();
                await s.CopyToAsync(m, ct);
                var lido = await extrator.ExtrairAsync(m.ToArray(), a.ArquivoTipo, ct);
                var conclusao = AnaliseAtestado.Comparar(a, nome, lido, hoje);
                (resultado, analise) = (conclusao.Resultado, new AnaliseIaDto(lido, conclusao.Alertas, conclusao.Resumo, null));
            }
            catch (Exception e) when (!ct.IsCancellationRequested)
            {
                log.LogWarning(e, "Falha na leitura do atestado {Id} pela IA", a.Id);
                (resultado, analise) = (ResultadoIa.Indisponivel,
                    new AnaliseIaDto(null, [], "Não foi possível ler o atestado com a IA agora. O RH pode pedir nova leitura.", e.GetType().Name));
            }
        }
        a.RegistrarAvaliacao(resultado, JsonSerializer.Serialize(analise, AtestadoCasosDeUso.Json),
            extrator.Disponivel ? extrator.Modelo : null, relogio.Agora);
        await db.SaveChangesAsync(ct);
    }
}

/// <summary>Ponto de entrada da fila (Hangfire ou na hora): abre um escopo próprio e assume a empresa do atestado.</summary>
public sealed class ExecutorAvaliacaoAtestado(IServiceScopeFactory escopos, ILogger<ExecutorAvaliacaoAtestado> log)
{
    public async Task ExecutarAsync(Guid tenantId, Guid atestadoId, CancellationToken ct)
    {
        using var escopo = escopos.CreateScope();
        escopo.ServiceProvider.GetRequiredService<IContextoSessao>().Assumir(Rotinas.RotinaPorEmpresa.UsuarioSistema, tenantId);
        try { await escopo.ServiceProvider.GetRequiredService<AvaliacaoAtestado>().AvaliarAsync(atestadoId, ct); }
        catch (Exception e) when (!ct.IsCancellationRequested) { log.LogError(e, "Avaliação do atestado {Id} falhou", atestadoId); throw; }
    }
}
