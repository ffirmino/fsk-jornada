using System.Globalization;
using System.Text.Json;
using System.Text.Json.Serialization;
using FskJornada.Application.Abstracoes;
using FskJornada.Calculo.Ponto;
using FskJornada.Domain.Comum;
using FskJornada.Domain.Core;
using FskJornada.Domain.Ponto;
using Microsoft.EntityFrameworkCore;

namespace FskJornada.Application.Ponto;

/// <summary>O que o usuário pode ver de espelho, decidido pelas permissões do perfil.</summary>
public enum EscopoEspelho { Proprio = 1, Equipe = 2, Todos = 3 }

public sealed record CabecalhoEspelho(
    Guid ColaboradorId, string Nome, string? Matricula, string? Cargo, string? Equipe, string Estabelecimento,
    string Empresa, string Cnpj, string Cpf, DateOnly Admissao, string? Jornada, string Fuso);

/// <summary>Ajuste que aparece no espelho (inclusive os pendentes, que ainda não contam).</summary>
public sealed record AjusteNoDia(Guid Id, DateOnly Data, TipoAjuste Tipo, StatusAjuste Status, string Detalhe, string Motivo);

public sealed record PeriodoInfo(StatusPeriodo Status, DateTimeOffset? FechadoEm, string? HashFechamento, int NumeroFechamento);

/// <summary>Espelho de um colaborador numa competência. <see cref="SemJornada"/> = não há como apurar.</summary>
public sealed record EspelhoDto(
    string Competencia, DateOnly De, DateOnly Ate, CabecalhoEspelho Colaborador, bool SemJornada,
    IReadOnlyList<DiaApurado> Dias, TotaisApuracao? Totais, DateTimeOffset GeradoEm,
    PeriodoInfo Periodo, IReadOnlyList<AjusteNoDia> Ajustes);

public sealed record ResumoEspelho(Guid ColaboradorId, string Nome, string? Cargo, string? Equipe, bool SemJornada, TotaisApuracao? Totais);

public sealed record EspelhoEquipeDto(string Competencia, DateOnly De, DateOnly Ate, PeriodoInfo Periodo, IReadOnlyList<ResumoEspelho> Colaboradores);

/// <summary>Empresa, fuso, hoje e as datas da competência pedida.</summary>
public sealed record FaixaApuracao(Tenant Tenant, TimeZoneInfo Fuso, DateOnly Hoje, string Competencia, DateOnly De, DateOnly Ate)
{
    public DateOnly PrimeiroDiaCompetencia => DateOnly.ParseExact(Competencia + "-01", "yyyy-MM-dd", CultureInfo.InvariantCulture);
}

/// <summary>
/// Espelho de ponto. Período aberto: calculado na hora (marcações imutáveis + ajustes vigentes + jornada +
/// feriados). Período fechado: a foto gravada no fechamento. Competência conforme o dia de início da empresa.
/// </summary>
public sealed class EspelhoCasosDeUso(IJornadaDbContext db, IContextoExecucao contexto, IRelogio relogio, EscopoColaboradores escopo)
{
    /// <summary>Serialização estável da foto (o hash depende dela).</summary>
    public static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web) { Converters = { new JsonStringEnumConverter() } };

    public async Task<EspelhoDto> ObterAsync(Guid? colaboradorId, string? competencia, EscopoEspelho nivel, CancellationToken ct)
    {
        var proprio = await escopo.ColaboradorDoUsuarioAsync(ct);
        var alvo = colaboradorId ?? proprio
                   ?? throw new DomainException("Seu usuário não está ligado a um colaborador. Peça ao RH para fazer o vínculo.", "sem_colaborador");
        await escopo.GarantirAcessoAsync(alvo, nivel, ct);

        var faixa = await FaixaAsync(competencia, ct);
        var c = await db.Colaboradores.AsNoTracking().FirstOrDefaultAsync(x => x.Id == alvo, ct)
                ?? throw new DomainException("Colaborador não encontrado.", "nao_encontrado");

        var periodo = await PeriodoAsync(faixa, ct);
        if (periodo is { Status: StatusPeriodo.Fechado } p
            && await FotoAsync(p, c.Id, ct) is { } foto)
            return foto;

        return (await CalcularAsync([c], faixa, Info(periodo), ct))[c.Id];
    }

    /// <summary>Totais do mês de todos que o usuário enxerga (coordenador: a árvore das equipes que gere; RH: todos).</summary>
    public async Task<EspelhoEquipeDto> EquipeAsync(string? competencia, EscopoEspelho nivel, CancellationToken ct)
    {
        if (nivel == EscopoEspelho.Proprio)
            throw new AcessoNegadoException("Seu perfil não acompanha espelhos de equipe.", "sem_permissao", 403);

        var faixa = await FaixaAsync(competencia, ct);
        var colaboradores = await DoPeriodo(faixa).OrderBy(c => c.Nome).ToListAsync(ct);
        if (nivel == EscopoEspelho.Equipe)
        {
            var visiveis = await escopo.VisiveisAsync(ct);
            colaboradores = colaboradores.Where(c => visiveis.Contains(c.Id)).ToList();
        }

        var periodo = await PeriodoAsync(faixa, ct);
        var info = Info(periodo);
        var espelhos = new Dictionary<Guid, EspelhoDto>();
        if (periodo is { Status: StatusPeriodo.Fechado } p)
            foreach (var f in await FotosAsync(p, ct))
                espelhos[f.Colaborador.ColaboradorId] = f;
        var faltando = colaboradores.Where(c => !espelhos.ContainsKey(c.Id)).ToList();
        foreach (var (id, e) in await CalcularAsync(faltando, faixa, info, ct)) espelhos[id] = e;

        var lista = colaboradores.Select(c => espelhos[c.Id])
            .Select(e => new ResumoEspelho(e.Colaborador.ColaboradorId, e.Colaborador.Nome, CargoDe(colaboradores, e), e.Colaborador.Equipe,
                e.SemJornada, e.Totais))
            .ToList();
        return new EspelhoEquipeDto(faixa.Competencia, faixa.De, faixa.Ate, info, lista);
    }

    /// <summary>Compatibilidade com o bloco 4 (listagem de marcações).</summary>
    public Task GarantirAcessoAsync(Guid colaboradorId, EscopoEspelho nivel, CancellationToken ct) =>
        escopo.GarantirAcessoAsync(colaboradorId, nivel, ct);

    // ---------- Usado pelo fechamento e pelos relatórios ----------

    /// <summary>Espelho de todos com vínculo na faixa: a foto quando o período está fechado, o cálculo na hora quando não.</summary>
    internal async Task<(List<Colaborador> Colaboradores, Dictionary<Guid, EspelhoDto> Espelhos, PeriodoInfo Periodo)> TodosAsync(
        FaixaApuracao faixa, CancellationToken ct)
    {
        var colaboradores = await DoPeriodo(faixa).OrderBy(c => c.Nome).ToListAsync(ct);
        var periodo = await PeriodoAsync(faixa, ct);
        var info = Info(periodo);
        var espelhos = new Dictionary<Guid, EspelhoDto>();
        if (periodo is { Status: StatusPeriodo.Fechado } p)
            foreach (var f in await FotosAsync(p, ct))
                espelhos[f.Colaborador.ColaboradorId] = f;
        var faltando = colaboradores.Where(c => !espelhos.ContainsKey(c.Id)).ToList();
        foreach (var (id, e) in await CalcularAsync(faltando, faixa, info, ct)) espelhos[id] = e;
        return (colaboradores.Where(c => espelhos.ContainsKey(c.Id)).ToList(), espelhos, info);
    }

    /// <summary>Colaboradores com vínculo em algum dia da faixa.</summary>
    internal IQueryable<Colaborador> DoPeriodo(FaixaApuracao f) => db.Colaboradores.AsNoTracking()
        .Where(c => c.DataAdmissao <= f.Ate && (c.DataDesligamento == null || c.DataDesligamento >= f.De));

    internal async Task<FaixaApuracao> FaixaAsync(string? competencia, CancellationToken ct)
    {
        var tenantId = contexto.TenantId ?? throw new TenantNaoInformadoException();
        var tenant = await db.Tenants.AsNoTracking().FirstAsync(t => t.Id == tenantId, ct);
        var fuso = TimeZoneInfo.FindSystemTimeZoneById(tenant.FusoHorario);
        var hoje = DateOnly.FromDateTime(TimeZoneInfo.ConvertTimeFromUtc(relogio.Agora.UtcDateTime, fuso));
        var (comp, de, ate) = Competencia(competencia, hoje, tenant.DiaInicioPeriodo);
        return new FaixaApuracao(tenant, fuso, hoje, comp, de, ate);
    }

    internal Task<PeriodoApuracao?> PeriodoAsync(FaixaApuracao f, CancellationToken ct)
    {
        var comp = f.PrimeiroDiaCompetencia;
        return db.Periodos.FirstOrDefaultAsync(p => p.Competencia == comp, ct);
    }

    internal static PeriodoInfo Info(PeriodoApuracao? p) =>
        p is null ? new PeriodoInfo(StatusPeriodo.Aberto, null, null, 0) : new PeriodoInfo(p.Status, p.FechadoEm, p.HashFechamento, p.NumeroFechamento);

    internal async Task<Dictionary<Guid, EspelhoDto>> CalcularAsync(IReadOnlyList<Colaborador> colaboradores, FaixaApuracao f, PeriodoInfo info, CancellationToken ct)
    {
        var resultado = new Dictionary<Guid, EspelhoDto>();
        if (colaboradores.Count == 0) return resultado;

        var ids = colaboradores.Select(c => c.Id).ToList();
        var estabelecimentos = await db.Estabelecimentos.AsNoTracking().ToDictionaryAsync(e => e.Id, e => e.Nome, ct);
        var equipes = await db.Equipes.AsNoTracking().ToDictionaryAsync(e => e.Id, e => e.Nome, ct);
        var jornadaIds = colaboradores.Where(c => c.JornadaId != null).Select(c => c.JornadaId!.Value).Distinct().ToList();
        var jornadas = await db.Jornadas.AsNoTracking().Where(j => jornadaIds.Contains(j.Id)).ToDictionaryAsync(j => j.Id, ct);
        var marcacoes = await MarcacoesAsync(ids, f, ct);
        var ajustes = await AjustesAsync(ids, f, ct);
        var feriados = await FeriadosAsync(f.De, f.Ate, ct);

        foreach (var c in colaboradores)
        {
            var jornada = c.JornadaId is { } jid ? jornadas.GetValueOrDefault(jid) : null;
            var cab = new CabecalhoEspelho(c.Id, c.Nome, c.Matricula, c.Cargo, c.EquipeId is { } e ? equipes.GetValueOrDefault(e) : null,
                estabelecimentos.GetValueOrDefault(c.EstabelecimentoId, ""), f.Tenant.RazaoSocial, f.Tenant.Cnpj, c.Cpf, c.DataAdmissao,
                jornada?.Nome, f.Tenant.FusoHorario);
            var aj = ajustes.GetValueOrDefault(c.Id, []);
            var noDia = aj.Where(a => a.Ajuste.DataReferencia >= f.De && a.Ajuste.DataReferencia <= f.Ate)
                .Select(a => new AjusteNoDia(a.Ajuste.Id, a.Ajuste.DataReferencia, a.Ajuste.Tipo, a.Ajuste.Status, a.Detalhe, a.Motivo))
                .ToList();

            if (jornada is null)
            {
                resultado[c.Id] = new EspelhoDto(f.Competencia, f.De, f.Ate, cab, true, [], null, relogio.Agora, info, noDia);
                continue;
            }

            var r = Apurar(c, jornada, feriados, marcacoes.GetValueOrDefault(c.Id, []), aj, f);
            resultado[c.Id] = new EspelhoDto(f.Competencia, f.De, f.Ate, cab, false,
                r.Dias.Where(d => d.Data >= f.De && d.Data <= f.Ate).ToList(), r.Totais, relogio.Agora, info, noDia);
        }
        return resultado;
    }

    // ---------- Apuração ----------

    private sealed record AjusteCarregado(Ajuste Ajuste, string Detalhe, string Motivo, DateTime? HoraMarcacao);

    private static ResultadoApuracao Apurar(Colaborador c, Jornada j, FeriadosDoPeriodo feriados, IReadOnlyList<Marcacao> originais,
                                            IReadOnlyList<AjusteCarregado> ajustes, FaixaApuracao f)
    {
        var vigentes = ajustes.Where(a => a.Ajuste.Vigente).Select(a => a.Ajuste).ToList();

        // Abonos por dia: soma dos intervalos; qualquer abono sem horário = dia inteiro.
        var abonos = vigentes.Where(a => a.Tipo == TipoAjuste.Abonar).GroupBy(a => a.DataReferencia)
            .ToDictionary(g => g.Key, g => (Minutos: g.Sum(a => a.AbonoMinutos ?? 0), Inteiro: g.Any(a => a.AbonoMinutos is null)));

        // A véspera entra fora do período só para levar a última saída (interjornada) e o turno que vira a meia-noite.
        var dias = new List<DiaPrevisto>();
        for (var d = f.De.AddDays(-1); d <= f.Ate; d = d.AddDays(1))
        {
            var noPeriodo = d >= f.De && d >= c.DataAdmissao && (c.DataDesligamento is null || d <= c.DataDesligamento);
            var feriado = feriados.Nome(d, c.EstabelecimentoId);
            var jd = j.Dia(d.DayOfWeek);
            var (abonoMin, abonoInteiro) = abonos.GetValueOrDefault(d);
            // Feriado no dia do DSR continua DSR (perde junto se houver falta na semana); o nome do feriado aparece.
            dias.Add(jd.Dsr ? new DiaPrevisto(d, TipoDia.Dsr, null, feriado, noPeriodo)
                : feriado is not null ? new DiaPrevisto(d, TipoDia.Feriado, null, feriado, noPeriodo)
                : jd.EhFolga ? new DiaPrevisto(d, TipoDia.Folga, null, null, noPeriodo)
                : new DiaPrevisto(d, TipoDia.Util, new HorarioPrevisto(jd.Entrada!.Value, jd.SaidaAlmoco, jd.RetornoAlmoco, jd.Saida!.Value), null, noPeriodo,
                    abonoMin, abonoInteiro));
        }

        var desconsideradas = vigentes.Where(a => a.Tipo == TipoAjuste.Desconsiderar && a.MarcacaoId is not null)
            .GroupBy(a => a.MarcacaoId!.Value).ToDictionary(g => g.Key, g => g.First());
        var marcacoes = originais.Select(m =>
        {
            var apurada = new MarcacaoApurada(m.DataHoraLocal, m.Nsr, m.ForaCerca, m.DistanciaM, OrigemMarcacao.Original, m.Id,
                Offline: m.Offline, GpsSimulado: m.GpsSimulado, Selfie: m.SelfieHash != null);
            return desconsideradas.TryGetValue(m.Id, out var a)
                ? apurada with { Origem = OrigemMarcacao.Desconsiderada, AjusteId = a.Id, AguardandoHomologacao = a.Status == StatusAjuste.Aprovado }
                : apurada;
        }).Concat(vigentes.Where(a => a.Tipo == TipoAjuste.Incluir && a.DataHoraProposta is not null).Select(a =>
            new MarcacaoApurada(a.DataHoraProposta!.Value, 0, null, null, OrigemMarcacao.Incluida, null, a.Id, a.Status == StatusAjuste.Aprovado)))
            .ToList();

        var regras = new RegrasApuracao(j.ToleranciaMarcacaoMin, j.ToleranciaDiariaMin, j.ModoHoraExtra == ModoHoraExtra.AposHorario,
            j.HoraExtraApos, j.PercHeUtil, j.PercHeDomingoFeriado, j.NoturnoInicio, j.NoturnoFim, j.PercNoturno);
        return MotorApuracao.Apurar(new EntradaApuracao(regras, dias, marcacoes, f.Hoje));
    }

    /// <summary>Da véspera do início até o dia seguinte ao fim (turnos que viram a meia-noite).</summary>
    private async Task<Dictionary<Guid, List<Marcacao>>> MarcacoesAsync(IReadOnlyCollection<Guid> colaboradores, FaixaApuracao f, CancellationToken ct)
    {
        var inicio = Utc(f.De.AddDays(-1), f.Fuso);
        var fim = Utc(f.Ate.AddDays(2), f.Fuso);
        var lista = await db.Marcacoes.AsNoTracking()
            .Where(m => colaboradores.Contains(m.ColaboradorId) && m.DataHoraUtc >= inicio && m.DataHoraUtc < fim)
            .OrderBy(m => m.Nsr).ToListAsync(ct);
        return lista.GroupBy(m => m.ColaboradorId).ToDictionary(g => g.Key, g => g.ToList());
    }

    /// <summary>Ajustes que ainda podem valer (pendentes, aprovados, homologados) da véspera ao fim.</summary>
    private async Task<Dictionary<Guid, List<AjusteCarregado>>> AjustesAsync(IReadOnlyCollection<Guid> colaboradores, FaixaApuracao f, CancellationToken ct)
    {
        var de = f.De.AddDays(-1);
        var lista = await db.Ajustes.AsNoTracking()
            .Where(a => colaboradores.Contains(a.ColaboradorId) && a.DataReferencia >= de && a.DataReferencia <= f.Ate
                        && a.Status != StatusAjuste.Rejeitado && a.Status != StatusAjuste.Cancelado)
            .OrderBy(a => a.SolicitadoEm).ToListAsync(ct);
        if (lista.Count == 0) return [];
        var motivos = await db.MotivosAjuste.AsNoTracking().ToDictionaryAsync(m => m.Id, m => m.Descricao, ct);
        var marcIds = lista.Where(a => a.MarcacaoId != null).Select(a => a.MarcacaoId!.Value).ToList();
        var horas = await db.Marcacoes.AsNoTracking().Where(m => marcIds.Contains(m.Id)).ToListAsync(ct);
        var horaDe = horas.ToDictionary(m => m.Id, m => m.DataHoraLocal);
        return lista.GroupBy(a => a.ColaboradorId).ToDictionary(g => g.Key, g => g.Select(a =>
        {
            var hora = a.MarcacaoId is { } mid ? horaDe.GetValueOrDefault(mid) : (DateTime?)null;
            return new AjusteCarregado(a, Detalhe(a, hora), motivos.GetValueOrDefault(a.MotivoId, ""), hora);
        }).ToList());
    }

    public static string Detalhe(Ajuste a, DateTime? horaMarcacao) => a.Tipo switch
    {
        TipoAjuste.Incluir => $"Incluir marcação às {a.DataHoraProposta:HH\\:mm}",
        TipoAjuste.Desconsiderar => horaMarcacao is { } h ? $"Desconsiderar a marcação das {h:HH\\:mm}" : "Desconsiderar marcação",
        _ => a.AbonoInicio is { } i && a.AbonoFim is { } fim ? $"Abonar das {i:HH\\:mm} às {fim:HH\\:mm}" : "Abonar o dia inteiro",
    };

    private async Task<FeriadosDoPeriodo> FeriadosAsync(DateOnly de, DateOnly ate, CancellationToken ct)
    {
        var anos = Enumerable.Range(de.AddDays(-1).Year, ate.Year - de.AddDays(-1).Year + 1).ToList();
        var nacionais = anos.SelectMany(FeriadosNacionais.Do).ToDictionary(f => f.Data, f => f.Descricao);
        var daEmpresa = await db.Feriados.AsNoTracking().ToListAsync(ct);
        var locais = daEmpresa.SelectMany(f => anos.Select(a => (f, data: f.NoAno(a))))
            .Where(x => x.data is not null)
            .Select(x => (Data: x.data!.Value, x.f.Descricao, x.f.EstabelecimentoId)).ToList();
        return new FeriadosDoPeriodo(nacionais, locais);
    }

    private sealed class FeriadosDoPeriodo(Dictionary<DateOnly, string> nacionais, List<(DateOnly Data, string Descricao, Guid? EstabelecimentoId)> locais)
    {
        public string? Nome(DateOnly d, Guid estabelecimentoId) =>
            nacionais.GetValueOrDefault(d)
            ?? locais.Where(l => l.Data == d && (l.EstabelecimentoId is null || l.EstabelecimentoId == estabelecimentoId))
                .Select(l => l.Descricao).FirstOrDefault();
    }

    // ---------- Fotos do fechamento ----------

    internal async Task<EspelhoDto?> FotoAsync(PeriodoApuracao p, Guid colaboradorId, CancellationToken ct)
    {
        var dados = await db.EspelhosFechados.AsNoTracking()
            .Where(e => e.PeriodoId == p.Id && e.NumeroFechamento == p.NumeroFechamento && e.ColaboradorId == colaboradorId)
            .Select(e => e.Dados).FirstOrDefaultAsync(ct);
        return dados is null ? null : Ler(dados, p);
    }

    private async Task<List<EspelhoDto>> FotosAsync(PeriodoApuracao p, CancellationToken ct)
    {
        var dados = await db.EspelhosFechados.AsNoTracking()
            .Where(e => e.PeriodoId == p.Id && e.NumeroFechamento == p.NumeroFechamento).Select(e => e.Dados).ToListAsync(ct);
        return dados.Select(d => Ler(d, p)).ToList();
    }

    private static EspelhoDto Ler(string dados, PeriodoApuracao p) =>
        JsonSerializer.Deserialize<EspelhoDto>(dados, Json)! with { Periodo = Info(p) };

    private static string? CargoDe(List<Colaborador> cs, EspelhoDto e) => cs.First(c => c.Id == e.Colaborador.ColaboradorId).Cargo;

    // ---------- Apoio ----------

    /// <summary>"2026-11" → datas conforme o dia de início. Vazio = competência de hoje.</summary>
    public static (string Competencia, DateOnly De, DateOnly Ate) Competencia(string? texto, DateOnly hoje, int diaInicio = 1)
    {
        DateOnly mes;
        if (string.IsNullOrWhiteSpace(texto)) mes = PeriodoApuracao.CompetenciaDe(hoje, diaInicio);
        else if (!DateOnly.TryParseExact(texto + "-01", "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out mes) || mes.Year < 2000)
            throw new DomainException("Competência inválida. Use o formato AAAA-MM.", "competencia_invalida");
        var (de, ate) = PeriodoApuracao.Intervalo(mes, diaInicio);
        if (de > hoje) throw new DomainException("Competência no futuro.", "competencia_invalida");
        return (mes.ToString("yyyy-MM", CultureInfo.InvariantCulture), de, ate);
    }

    internal static DateTimeOffset Utc(DateOnly d, TimeZoneInfo fuso) =>
        new(TimeZoneInfo.ConvertTimeToUtc(d.ToDateTime(TimeOnly.MinValue), fuso), TimeSpan.Zero);
}
