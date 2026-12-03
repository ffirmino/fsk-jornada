using Microsoft.Extensions.Logging;
using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using FskJornada.Application.Abstracoes;
using FskJornada.Calculo.Ponto;
using FskJornada.Domain.Comum;
using FskJornada.Domain.Ponto;
using Microsoft.EntityFrameworkCore;

namespace FskJornada.Application.Ponto;

public sealed record PeriodoDto(
    string Competencia, DateOnly Inicio, DateOnly Fim, StatusPeriodo Status, bool EmCurso,
    DateTimeOffset? FechadoEm, string? FechadoPor, string? HashFechamento, int NumeroFechamento,
    string? MotivoReabertura, int AjustesPendentes, int AjustesAguardandoHomologacao);

public sealed record ConfiguracaoApuracao(int DiaInicioPeriodo, bool ExigeHomologacaoIndividual, bool PodeMudarDiaInicio);

public sealed record SalvarConfiguracaoApuracao(int DiaInicioPeriodo, bool ExigeHomologacaoIndividual);

public sealed record IntegridadeDto(DateTimeOffset? VerificadaEm, int Colaboradores, long Marcacoes, int Falhas, JsonElement? Detalhes);

public sealed record InconsistenciaColaborador(Guid ColaboradorId, string Nome, IReadOnlyList<DateOnly> Dias);

public sealed record PendenciasPeriodo(
    PeriodoDto Periodo, IReadOnlyList<AjusteDto> Ajustes, IReadOnlyList<InconsistenciaColaborador> Inconsistencias,
    IReadOnlyList<string> SemJornada, IReadOnlyList<string> Bloqueios, bool PodeFechar);

/// <summary>
/// Períodos de apuração e fechamento (RH). Fechar exige: período encerrado, nenhum ajuste com o gestor,
/// nenhum dia com marcação ímpar e, se a empresa exige homologação individual, nada aguardando homologação
/// (senão os aprovados são homologados em lote). A foto do espelho de cada pessoa fica gravada com hash.
/// </summary>
public sealed class PeriodoCasosDeUso(
    IJornadaDbContext db, IContextoExecucao contexto, IRelogio relogio, EspelhoCasosDeUso espelho, AjusteCasosDeUso ajustes,
    EscopoColaboradores escopo, AceiteCasosDeUso aceites, BancoHorasCasosDeUso banco,
    Contabilidade.ContabilidadeCasosDeUso contabilidade, Microsoft.Extensions.Logging.ILogger<PeriodoCasosDeUso> log)
{
    public async Task<ConfiguracaoApuracao> ConfiguracaoAsync(CancellationToken ct)
    {
        var tenant = (await espelho.FaixaAsync(null, ct)).Tenant;
        return new ConfiguracaoApuracao(tenant.DiaInicioPeriodo, tenant.ExigeHomologacaoIndividual, await PodeMudarDiaAsync(ct));
    }

    public async Task<ConfiguracaoApuracao> SalvarConfiguracaoAsync(SalvarConfiguracaoApuracao cmd, CancellationToken ct)
    {
        var id = contexto.TenantId ?? throw new TenantNaoInformadoException();
        var tenant = await db.Tenants.FirstAsync(t => t.Id == id, ct);
        if (cmd.DiaInicioPeriodo != tenant.DiaInicioPeriodo && !await PodeMudarDiaAsync(ct))
            throw new DomainException("Já existe período fechado ou em fechamento: o dia de início não pode mudar.", "periodo_ja_fechado");
        tenant.ConfigurarApuracao(cmd.DiaInicioPeriodo, cmd.ExigeHomologacaoIndividual);
        await db.SaveChangesAsync(ct);
        return new ConfiguracaoApuracao(tenant.DiaInicioPeriodo, tenant.ExigeHomologacaoIndividual, await PodeMudarDiaAsync(ct));
    }

    /// <summary>As 12 últimas competências (a atual primeiro) e as que já foram movimentadas.</summary>
    public async Task<IReadOnlyList<PeriodoDto>> ListarAsync(CancellationToken ct)
    {
        var faixa = await espelho.FaixaAsync(null, ct);
        var dia = faixa.Tenant.DiaInicioPeriodo;
        var atual = faixa.PrimeiroDiaCompetencia;
        var salvos = await db.Periodos.AsNoTracking().ToDictionaryAsync(p => p.Competencia, ct);
        var competencias = Enumerable.Range(0, 12).Select(i => atual.AddMonths(-i)).Union(salvos.Keys).OrderByDescending(c => c).ToList();

        var inicio = competencias.Min(c => PeriodoApuracao.Intervalo(c, dia).Inicio);
        var abertos = await db.Ajustes.AsNoTracking()
            .Where(a => a.DataReferencia >= inicio && (a.Status == StatusAjuste.PendenteGestor || a.Status == StatusAjuste.Aprovado))
            .Select(a => new { a.DataReferencia, a.Status }).ToListAsync(ct);
        var porComp = abertos.GroupBy(a => PeriodoApuracao.CompetenciaDe(a.DataReferencia, dia)).ToDictionary(g => g.Key, g => g.ToList());
        var nomes = await NomesAsync(salvos.Values.Select(p => p.FechadoPor), ct);

        return competencias.Select(c =>
        {
            var p = salvos.GetValueOrDefault(c);
            var (i, f) = p is null ? PeriodoApuracao.Intervalo(c, dia) : (p.DataInicio, p.DataFim);
            var aj = porComp.GetValueOrDefault(c) ?? [];
            return Dto(c, i, f, p, faixa.Hoje, nomes, aj.Count(a => a.Status == StatusAjuste.PendenteGestor), aj.Count(a => a.Status == StatusAjuste.Aprovado));
        }).ToList();
    }

    public async Task<PendenciasPeriodo> PendenciasAsync(string competencia, Acesso acesso, CancellationToken ct)
    {
        var faixa = await espelho.FaixaAsync(competencia, ct);
        var periodo = await espelho.PeriodoAsync(faixa, ct);
        var abertos = (await ajustes.ListarAsync(CaixaAjustes.Todos, null, faixa.Competencia, null, acesso, ct))
            .Where(a => a.Status is StatusAjuste.PendenteGestor or StatusAjuste.Aprovado).OrderBy(a => a.Data).ToList();

        var inconsistencias = new List<InconsistenciaColaborador>();
        var semJornada = new List<string>();
        if (periodo is not { Status: StatusPeriodo.Fechado })
        {
            var colaboradores = await espelho.DoPeriodo(faixa).OrderBy(c => c.Nome).ToListAsync(ct);
            var calculados = await espelho.CalcularAsync(colaboradores, faixa, EspelhoCasosDeUso.Info(periodo), ct);
            foreach (var c in colaboradores)
            {
                var e = calculados[c.Id];
                if (e.SemJornada) { semJornada.Add(c.Nome); continue; }
                var dias = e.Dias.Where(d => d.Situacao == SituacaoDia.Inconsistente).Select(d => d.Data).ToList();
                if (dias.Count > 0) inconsistencias.Add(new InconsistenciaColaborador(c.Id, c.Nome, dias));
            }
        }

        var bloqueios = Bloqueios(faixa, periodo, abertos, inconsistencias);
        var nomes = await NomesAsync([periodo?.FechadoPor], ct);
        var dto = Dto(faixa.PrimeiroDiaCompetencia, faixa.De, faixa.Ate, periodo, faixa.Hoje, nomes,
            abertos.Count(a => a.Status == StatusAjuste.PendenteGestor), abertos.Count(a => a.Status == StatusAjuste.Aprovado));
        return new PendenciasPeriodo(dto, abertos, inconsistencias, semJornada, bloqueios, bloqueios.Count == 0);
    }

    public async Task<PeriodoDto> IniciarFechamentoAsync(string competencia, CancellationToken ct)
    {
        var (faixa, periodo) = await ObterOuCriarAsync(competencia, ct);
        periodo.IniciarFechamento();
        await db.SaveChangesAsync(ct);
        return await UmAsync(faixa, periodo, ct);
    }

    public async Task<PeriodoDto> FecharAsync(string competencia, Acesso acesso, CancellationToken ct)
    {
        var pend = await PendenciasAsync(competencia, acesso, ct);
        if (!pend.PodeFechar)
            throw new DomainException("Não dá para fechar ainda: " + string.Join("; ", pend.Bloqueios) + ".", "periodo_com_pendencias");

        var contextoEf = (DbContext)db;
        await using var tx = await contextoEf.Database.BeginTransactionAsync(ct);
        var (faixa, periodo) = await ObterOuCriarAsync(competencia, ct);
        var agora = relogio.Agora;
        var ator = acesso.Ator(escopo.UsuarioId, contexto.Ip);

        // Aprovados pelo gestor são homologados em lote pelo RH que fecha.
        var aprovados = await db.Ajustes.Include(a => a.Eventos)
            .Where(a => a.DataReferencia >= faixa.De && a.DataReferencia <= faixa.Ate && a.Status == StatusAjuste.Aprovado).ToListAsync(ct);
        foreach (var a in aprovados) a.Homologar(ator, "Homologado no fechamento do período", agora);
        await db.SaveChangesAsync(ct);

        // Foto de cada pessoa, já com os ajustes homologados.
        var numero = periodo.NumeroFechamento + 1;
        var info = new PeriodoInfo(StatusPeriodo.Fechado, agora, null, numero);
        var colaboradores = await espelho.DoPeriodo(faixa).OrderBy(c => c.Id).ToListAsync(ct);
        var calculados = await espelho.CalcularAsync(colaboradores, faixa, info, ct);
        var resumo = new StringBuilder();
        foreach (var c in colaboradores)
        {
            var json = JsonSerializer.Serialize(calculados[c.Id], EspelhoCasosDeUso.Json);
            var hash = Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(json)));
            db.EspelhosFechados.Add(new EspelhoFechado(periodo.Id, numero, c.Id, json, hash));
            resumo.Append(c.Id.ToString("N")).Append(':').Append(hash).Append('\n');
        }
        var hashPeriodo = Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(
            $"{faixa.Tenant.Id:N}|{faixa.Competencia}|{numero}\n{resumo}")));
        periodo.Fechar(escopo.UsuarioId, agora, faixa.Hoje, hashPeriodo);
        await banco.RegistrarFechamentoAsync(faixa, periodo, colaboradores, calculados, ct); // saldo do mês vai para o banco
        await db.SaveChangesAsync(ct);
        await tx.CommitAsync(ct);
        // Cada colaborador recebe o espelho congelado para dar o aceite (ou contestar).
        await aceites.AvisarFechamentoAsync(faixa, colaboradores.Select(c => c.Id).ToList(), ct);
        // Envio automático para a contabilidade (se ligado). Falha aqui não desfaz o fechamento.
        try { await contabilidade.AoFecharAsync(faixa.Competencia, ct); }
        catch (Exception e) when (!ct.IsCancellationRequested) { log.LogError(e, "Envio automático à contabilidade falhou ({Comp})", faixa.Competencia); }
        return await UmAsync(faixa, periodo, ct);
    }

    public async Task<PeriodoDto> ReabrirAsync(string competencia, string? motivo, CancellationToken ct)
    {
        var (faixa, periodo) = await ObterOuCriarAsync(competencia, ct);
        periodo.Reabrir(escopo.UsuarioId, motivo ?? "", relogio.Agora);
        await db.SaveChangesAsync(ct);
        return await UmAsync(faixa, periodo, ct);
    }

    /// <summary>Última verificação diária da cadeia de hashes desta empresa.</summary>
    public async Task<IntegridadeDto> IntegridadeAsync(CancellationToken ct)
    {
        var v = await db.VerificacoesCadeia.AsNoTracking().OrderByDescending(x => x.ExecutadaEm).FirstOrDefaultAsync(ct);
        return v is null ? new IntegridadeDto(null, 0, 0, 0, null)
            : new IntegridadeDto(v.ExecutadaEm, v.Colaboradores, v.Marcacoes, v.QuantidadeFalhas,
                v.QuantidadeFalhas == 0 ? null : JsonDocument.Parse(v.Falhas).RootElement.Clone());
    }

    // ---------- Apoio ----------

    private static List<string> Bloqueios(FaixaApuracao f, PeriodoApuracao? p, List<AjusteDto> abertos, List<InconsistenciaColaborador> inc)
    {
        var b = new List<string>();
        if (p is { Status: StatusPeriodo.Fechado }) b.Add("o período já está fechado");
        if (f.Ate >= f.Hoje) b.Add($"o período só termina em {f.Ate:dd/MM/yyyy}");
        var comGestor = abertos.Count(a => a.Status == StatusAjuste.PendenteGestor);
        if (comGestor > 0) b.Add($"{comGestor} {(comGestor == 1 ? "ajuste está" : "ajustes estão")} com o gestor");
        var aguardando = abertos.Count(a => a.Status == StatusAjuste.Aprovado);
        if (aguardando > 0 && f.Tenant.ExigeHomologacaoIndividual)
            b.Add($"{aguardando} {(aguardando == 1 ? "ajuste aguarda" : "ajustes aguardam")} homologação individual");
        var dias = inc.Sum(i => i.Dias.Count);
        if (dias > 0) b.Add($"{dias} {(dias == 1 ? "dia" : "dias")} com marcação ímpar em {inc.Count} {(inc.Count == 1 ? "pessoa" : "pessoas")}");
        return b;
    }

    private async Task<(FaixaApuracao, PeriodoApuracao)> ObterOuCriarAsync(string competencia, CancellationToken ct)
    {
        var faixa = await espelho.FaixaAsync(competencia, ct);
        var comp = faixa.PrimeiroDiaCompetencia;
        var periodo = await db.Periodos.FirstOrDefaultAsync(p => p.Competencia == comp, ct);
        if (periodo is null)
        {
            periodo = new PeriodoApuracao(comp, faixa.De, faixa.Ate);
            db.Periodos.Add(periodo);
        }
        return (faixa, periodo);
    }

    private async Task<PeriodoDto> UmAsync(FaixaApuracao f, PeriodoApuracao p, CancellationToken ct)
    {
        var abertos = await db.Ajustes.AsNoTracking()
            .Where(a => a.DataReferencia >= p.DataInicio && a.DataReferencia <= p.DataFim
                        && (a.Status == StatusAjuste.PendenteGestor || a.Status == StatusAjuste.Aprovado))
            .Select(a => a.Status).ToListAsync(ct);
        return Dto(p.Competencia, p.DataInicio, p.DataFim, p, f.Hoje, await NomesAsync([p.FechadoPor], ct),
            abertos.Count(s => s == StatusAjuste.PendenteGestor), abertos.Count(s => s == StatusAjuste.Aprovado));
    }

    private static PeriodoDto Dto(DateOnly comp, DateOnly inicio, DateOnly fim, PeriodoApuracao? p, DateOnly hoje,
                                  Dictionary<Guid, string> nomes, int pendentes, int aguardando) =>
        new(comp.ToString("yyyy-MM", CultureInfo.InvariantCulture), inicio, fim, p?.Status ?? StatusPeriodo.Aberto, fim >= hoje,
            p?.FechadoEm, p?.FechadoPor is { } u ? nomes.GetValueOrDefault(u) : null, p?.HashFechamento, p?.NumeroFechamento ?? 0,
            p?.MotivoReabertura, pendentes, aguardando);

    private async Task<Dictionary<Guid, string>> NomesAsync(IEnumerable<Guid?> ids, CancellationToken ct)
    {
        var lista = ids.OfType<Guid>().Distinct().ToList();
        return lista.Count == 0 ? [] : await db.Usuarios.AsNoTracking().Where(u => lista.Contains(u.Id)).ToDictionaryAsync(u => u.Id, u => u.Nome, ct);
    }

    private async Task<bool> PodeMudarDiaAsync(CancellationToken ct) =>
        !await db.Periodos.AnyAsync(p => p.NumeroFechamento > 0 || p.Status != StatusPeriodo.Aberto, ct);
}
