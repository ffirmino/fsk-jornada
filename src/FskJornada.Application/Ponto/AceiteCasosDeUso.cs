using System.Globalization;
using FskJornada.Application.Abstracoes;
using FskJornada.Application.Comum;
using FskJornada.Domain.Comum;
using FskJornada.Domain.Core;
using FskJornada.Domain.Ponto;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;

namespace FskJornada.Application.Ponto;

public sealed record AceiteDto(
    Guid PeriodoId, string Competencia, DateOnly Inicio, DateOnly Fim, int NumeroFechamento, DateTimeOffset? FechadoEm,
    string HashEspelho, SituacaoAceite? Situacao, string? Motivo, DateTimeOffset? RespondidoEm, string? Origem, bool PodeResponder);

public sealed record ResponderAceite(SituacaoAceite Situacao, string? Motivo, string? Origem);

public sealed record AceiteColaboradorDto(Guid ColaboradorId, string Colaborador, string? Equipe, SituacaoAceite? Situacao,
                                          string? Motivo, DateTimeOffset? RespondidoEm, string? Origem);

public sealed record AceitesPeriodoDto(string Competencia, int NumeroFechamento, int Total, int Aceitos, int Contestados, int Pendentes,
                                       IReadOnlyList<AceiteColaboradorDto> Itens);

/// <summary>
/// Aceite do espelho: no fechamento, cada colaborador recebe o espelho congelado (EspelhoFechado) e responde
/// "de acordo" ou "contesto" com o motivo. O aceite fica preso ao hash daquela foto e ao número do fechamento:
/// se o período for reaberto e fechado de novo, pede-se novo aceite. Aceito é definitivo; contestado pode virar aceito.
/// </summary>
public sealed class AceiteCasosDeUso(
    IJornadaDbContext db, IContextoExecucao contexto, IRelogio relogio, EscopoColaboradores escopo, EspelhoCasosDeUso espelho,
    IEnviadorEmail email, IConfiguracaoPortal portal, ILogger<AceiteCasosDeUso> log)
{
    private static readonly string[] Origens = ["Portal", "Android"];

    /// <summary>Aceite do próprio colaborador para uma competência (null = período ainda não fechado).</summary>
    public async Task<AceiteDto?> MeuAsync(string competencia, CancellationToken ct)
    {
        var colaborador = await ProprioAsync(ct);
        var faixa = await espelho.FaixaAsync(competencia, ct);
        var periodo = await espelho.PeriodoAsync(faixa, ct);
        if (periodo is not { Status: StatusPeriodo.Fechado }) return null;
        var foto = await FotoAsync(periodo, colaborador, ct);
        if (foto is null) return null;
        var aceite = await db.AceitesEspelho.AsNoTracking().FirstOrDefaultAsync(a => a.PeriodoId == periodo.Id
            && a.NumeroFechamento == periodo.NumeroFechamento && a.ColaboradorId == colaborador, ct);
        return Dto(periodo, foto.Hash, aceite);
    }

    /// <summary>Fechamentos vigentes que o colaborador ainda não aceitou (para o aviso na Início e no app).</summary>
    public async Task<IReadOnlyList<AceiteDto>> PendentesAsync(CancellationToken ct)
    {
        var colaborador = await escopo.ColaboradorDoUsuarioAsync(ct);
        if (colaborador is null) return [];
        var fotos = await (from f in db.EspelhosFechados.AsNoTracking()
                           join p in db.Periodos.AsNoTracking() on f.PeriodoId equals p.Id
                           where f.ColaboradorId == colaborador && p.Status == StatusPeriodo.Fechado && f.NumeroFechamento == p.NumeroFechamento
                           select new { Periodo = p, f.Hash }).ToListAsync(ct);
        var aceites = await db.AceitesEspelho.AsNoTracking().Where(a => a.ColaboradorId == colaborador).ToListAsync(ct);
        return fotos
            .Select(f => (f, Aceite: aceites.FirstOrDefault(a => a.PeriodoId == f.Periodo.Id && a.NumeroFechamento == f.Periodo.NumeroFechamento)))
            .Where(x => x.Aceite is not { Situacao: SituacaoAceite.Aceito })
            .OrderByDescending(x => x.f.Periodo.Competencia)
            .Select(x => Dto(x.f.Periodo, x.f.Hash, x.Aceite)).ToList();
    }

    public async Task<AceiteDto> ResponderAsync(string competencia, ResponderAceite cmd, CancellationToken ct)
    {
        var colaborador = await ProprioAsync(ct);
        var faixa = await espelho.FaixaAsync(competencia, ct);
        var periodo = await espelho.PeriodoAsync(faixa, ct);
        if (periodo is not { Status: StatusPeriodo.Fechado })
            throw new DomainException("O período ainda não foi fechado: o aceite é pedido no fechamento.", "periodo_nao_fechado");
        var foto = await FotoAsync(periodo, colaborador, ct)
                   ?? throw new DomainException("Você não tem espelho neste fechamento.", "sem_espelho_fechado");
        var origem = Origens.FirstOrDefault(o => string.Equals(o, cmd.Origem, StringComparison.OrdinalIgnoreCase)) ?? "Portal";

        var aceite = await db.AceitesEspelho.FirstOrDefaultAsync(a => a.PeriodoId == periodo.Id
            && a.NumeroFechamento == periodo.NumeroFechamento && a.ColaboradorId == colaborador, ct);
        var agora = relogio.Agora;
        if (aceite is null)
        {
            aceite = new AceiteEspelho(periodo.Id, periodo.NumeroFechamento, colaborador, escopo.UsuarioId, foto.Hash,
                cmd.Situacao, cmd.Motivo, contexto.Ip, origem, agora);
            db.AceitesEspelho.Add(aceite);
        }
        else
        {
            aceite.Responder(cmd.Situacao, cmd.Motivo, agora);
        }
        await db.SaveChangesAsync(ct);

        if (aceite.Situacao == SituacaoAceite.Contestado)
            await AvisarContestacaoAsync(faixa, aceite, colaborador, ct);
        return Dto(periodo, foto.Hash, aceite);
    }

    /// <summary>RH: quem já aceitou, contestou ou ainda não respondeu o fechamento vigente da competência.</summary>
    public async Task<AceitesPeriodoDto> DoPeriodoAsync(string competencia, CancellationToken ct)
    {
        var faixa = await espelho.FaixaAsync(competencia, ct);
        var periodo = await espelho.PeriodoAsync(faixa, ct);
        if (periodo is not { Status: StatusPeriodo.Fechado })
            return new AceitesPeriodoDto(faixa.Competencia, periodo?.NumeroFechamento ?? 0, 0, 0, 0, 0, []);

        var fotos = await db.EspelhosFechados.AsNoTracking()
            .Where(f => f.PeriodoId == periodo.Id && f.NumeroFechamento == periodo.NumeroFechamento).Select(f => f.ColaboradorId).ToListAsync(ct);
        var colaboradores = await db.Colaboradores.AsNoTracking().Where(c => fotos.Contains(c.Id)).ToListAsync(ct);
        var equipes = await db.Equipes.AsNoTracking().ToDictionaryAsync(e => e.Id, e => e.Nome, ct);
        var aceites = await db.AceitesEspelho.AsNoTracking()
            .Where(a => a.PeriodoId == periodo.Id && a.NumeroFechamento == periodo.NumeroFechamento).ToDictionaryAsync(a => a.ColaboradorId, ct);

        var itens = colaboradores
            .Select(c =>
            {
                var a = aceites.GetValueOrDefault(c.Id);
                return new AceiteColaboradorDto(c.Id, c.Nome, c.EquipeId is { } e ? equipes.GetValueOrDefault(e) : null,
                    a?.Situacao, a?.Motivo, a?.RespondidoEm, a?.Origem);
            })
            // Contestados primeiro (precisam de atenção), depois os sem resposta.
            .OrderBy(i => i.Situacao switch { SituacaoAceite.Contestado => 0, null => 1, _ => 2 }).ThenBy(i => i.Colaborador).ToList();
        return new AceitesPeriodoDto(faixa.Competencia, periodo.NumeroFechamento, itens.Count,
            itens.Count(i => i.Situacao == SituacaoAceite.Aceito), itens.Count(i => i.Situacao == SituacaoAceite.Contestado),
            itens.Count(i => i.Situacao is null), itens);
    }

    /// <summary>Depois do fechamento: um e-mail para cada colaborador com acesso pedindo o aceite (melhor esforço).</summary>
    public async Task AvisarFechamentoAsync(FaixaApuracao faixa, IReadOnlyCollection<Guid> colaboradores, CancellationToken ct)
    {
        try
        {
            var vinculos = await db.UsuariosTenants.AsNoTracking()
                .Where(v => v.Ativo && v.ColaboradorId != null && colaboradores.Contains(v.ColaboradorId.Value)).ToListAsync(ct);
            var ids = vinculos.Select(v => v.UsuarioId).ToList();
            var usuarios = await db.Usuarios.AsNoTracking().Where(u => ids.Contains(u.Id) && u.Ativo).ToListAsync(ct);
            var link = $"{portal.UrlBase.TrimEnd('/')}/espelho?competencia={faixa.Competencia}";
            foreach (var u in usuarios)
                await EnviarAsync(new MensagemEmail(u.Email, u.Nome, $"Seu espelho de ponto de {Mes(faixa)} está fechado: confira e dê o aceite",
                    ModeloEmail.Moldura(faixa.Tenant, $"""
                        <p>Olá, {ModeloEmail.H(u.Nome)}!</p>
                        <p>O RH fechou o período de {faixa.De:dd/MM} a {faixa.Ate:dd/MM/yyyy}. Confira as suas marcações, horas e abonos
                        e responda se está <b>de acordo</b> — ou conteste, dizendo o que está errado.</p>
                        {ModeloEmail.Botao(faixa.Tenant, link, "Conferir e dar o aceite")}
                        """),
                    $"O período de {faixa.De:dd/MM} a {faixa.Ate:dd/MM/yyyy} foi fechado. Confira e dê o aceite em {link}"), ct);
        }
        catch (Exception e) when (!ct.IsCancellationRequested) { log.LogWarning(e, "Falha ao avisar o fechamento de {Competencia}", faixa.Competencia); }
    }

    // ---------- Apoio ----------

    private async Task<Guid> ProprioAsync(CancellationToken ct) => await escopo.ColaboradorDoUsuarioAsync(ct)
        ?? throw new DomainException("Seu usuário não está ligado a um colaborador.", "sem_colaborador");

    private Task<EspelhoFechado?> FotoAsync(PeriodoApuracao p, Guid colaborador, CancellationToken ct) =>
        db.EspelhosFechados.AsNoTracking().FirstOrDefaultAsync(f => f.PeriodoId == p.Id && f.NumeroFechamento == p.NumeroFechamento
                                                                    && f.ColaboradorId == colaborador, ct);

    private static AceiteDto Dto(PeriodoApuracao p, string hash, AceiteEspelho? a) =>
        new(p.Id, p.Competencia.ToString("yyyy-MM", CultureInfo.InvariantCulture), p.DataInicio, p.DataFim, p.NumeroFechamento, p.FechadoEm,
            hash, a?.Situacao, a?.Motivo, a?.RespondidoEm, a?.Origem, PodeResponder: a is not { Situacao: SituacaoAceite.Aceito });

    private async Task AvisarContestacaoAsync(FaixaApuracao faixa, AceiteEspelho a, Guid colaboradorId, CancellationToken ct)
    {
        try
        {
            var nome = await db.Colaboradores.AsNoTracking().Where(c => c.Id == colaboradorId).Select(c => c.Nome).FirstAsync(ct);
            var vinculos = await db.UsuariosTenants.AsNoTracking().Where(v => v.Ativo).ToListAsync(ct);
            var ids = vinculos.Where(v => v.Perfis.Contains(Perfil.RH) && v.ColaboradorId != colaboradorId).Select(v => v.UsuarioId).ToList();
            var link = $"{portal.UrlBase.TrimEnd('/')}/fechamento?competencia={faixa.Competencia}";
            foreach (var u in await db.Usuarios.AsNoTracking().Where(u => ids.Contains(u.Id) && u.Ativo).ToListAsync(ct))
                await EnviarAsync(new MensagemEmail(u.Email, u.Nome, $"{nome} contestou o espelho de {Mes(faixa)}",
                    ModeloEmail.Moldura(faixa.Tenant, $"""
                        <p>Olá, {ModeloEmail.H(u.Nome)}!</p>
                        <p><b>{ModeloEmail.H(nome)}</b> não concordou com o espelho do período {faixa.De:dd/MM} a {faixa.Ate:dd/MM/yyyy}:</p>
                        <p style="background:#f3f6f5;border-radius:12px;padding:12px 16px"><i>{ModeloEmail.H(a.Motivo ?? "")}</i></p>
                        {ModeloEmail.Botao(faixa.Tenant, link, "Ver aceites do fechamento")}
                        """),
                    $"{nome} contestou o espelho de {faixa.Competencia}: {a.Motivo}"), ct);
        }
        catch (Exception e) when (!ct.IsCancellationRequested) { log.LogWarning(e, "Falha ao avisar contestação"); }
    }

    private static string Mes(FaixaApuracao f) =>
        f.PrimeiroDiaCompetencia.ToString("MMMM/yyyy", new CultureInfo("pt-BR"));

    private async Task EnviarAsync(MensagemEmail m, CancellationToken ct)
    {
        try { await email.EnviarAsync(m, ct); }
        catch (Exception e) when (!ct.IsCancellationRequested) { log.LogWarning(e, "Falha ao enviar aviso de aceite para {Para}", m.Para); }
    }
}
