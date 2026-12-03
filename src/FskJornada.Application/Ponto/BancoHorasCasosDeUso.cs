using FskJornada.Application.Abstracoes;
using FskJornada.Application.Comum;
using FskJornada.Domain.Comum;
using FskJornada.Domain.Core;
using FskJornada.Domain.Ponto;
using Microsoft.EntityFrameworkCore;

namespace FskJornada.Application.Ponto;

public sealed record ConfiguracaoBancoDto(bool Ativo, int PrazoMeses);
public sealed record MovimentoBancoDto(Guid Id, TipoMovimentoBanco Tipo, DateOnly Data, int Minutos, int SaldoApos, string Descricao,
                                       string? CompetenciaFolha, DateOnly? Vencimento, string? LancadoPor, DateTimeOffset LancadoEm);
public sealed record ExtratoBancoDto(Guid ColaboradorId, string Colaborador, bool Participa, int Saldo, int PreviaMesAberto, string? CompetenciaAberta,
                                     int AVencer30Dias, IReadOnlyList<CreditoAberto> Creditos, IReadOnlyList<MovimentoBancoDto> Movimentos);
public sealed record LinhaPainelBanco(Guid ColaboradorId, string Colaborador, string? Equipe, int Saldo, int PreviaMesAberto, int AVencer30Dias,
                                      DateOnly? ProximoVencimento, int PagoNoMes);
public sealed record PainelBancoDto(bool Ativo, int PrazoMeses, string CompetenciaAberta, int SaldoTotal, int AVencer30Dias,
                                    IReadOnlyList<LinhaPainelBanco> Pessoas);
public sealed record LancarBanco(Guid ColaboradorId, TipoMovimentoBanco Tipo, int Minutos, string? CompetenciaFolha, string Motivo);

/// <summary>
/// Banco de horas. O saldo de cada mês fechado (de quem é CLT) entra como um movimento; o RH paga ou desconta em folha
/// e faz ajustes; a rotina baixa o crédito que venceu sem ser compensado (vira hora extra a pagar). Saldo por PEPS.
/// </summary>
public sealed class BancoHorasCasosDeUso(
    IJornadaDbContext db, IContextoExecucao contexto, IRelogio relogio, EscopoColaboradores escopo, EspelhoCasosDeUso espelho)
{
    public async Task<ConfiguracaoBancoDto> ConfiguracaoAsync(CancellationToken ct)
    {
        var t = (await espelho.FaixaAsync(null, ct)).Tenant;
        return new(t.BancoHorasAtivo, t.BancoHorasPrazoMeses);
    }

    public async Task<ConfiguracaoBancoDto> ConfigurarAsync(ConfiguracaoBancoDto cmd, CancellationToken ct)
    {
        var id = contexto.TenantId ?? throw new TenantNaoInformadoException();
        var t = await db.Tenants.FirstAsync(x => x.Id == id, ct);
        t.ConfigurarBancoHoras(cmd.Ativo, cmd.PrazoMeses);
        await db.SaveChangesAsync(ct);
        return new(t.BancoHorasAtivo, t.BancoHorasPrazoMeses);
    }

    /// <summary>No fechamento: o saldo do mês de cada CLT vai para o banco (refechar atualiza o mesmo movimento).</summary>
    internal async Task RegistrarFechamentoAsync(FaixaApuracao faixa, PeriodoApuracao periodo, IReadOnlyList<Colaborador> colaboradores,
                                                 IReadOnlyDictionary<Guid, EspelhoDto> espelhos, CancellationToken ct)
    {
        if (!faixa.Tenant.BancoHorasAtivo) return;
        var existentes = await db.MovimentosBanco.Where(m => m.PeriodoId == periodo.Id && m.Tipo == TipoMovimentoBanco.Apuracao)
            .ToDictionaryAsync(m => m.ColaboradorId, ct);
        foreach (var c in colaboradores.Where(c => c.TipoVinculo == TipoVinculo.CLT))
        {
            if (espelhos.GetValueOrDefault(c.Id)?.Totais is not { } totais) continue;
            var doMes = SaldoDoMes(totais);
            if (existentes.TryGetValue(c.Id, out var m)) m.AtualizarApuracao(doMes, faixa.Ate, faixa.Tenant.BancoHorasPrazoMeses, relogio.Agora);
            else if (doMes != 0)
                db.MovimentosBanco.Add(MovimentoBanco.Apuracao(c.Id, periodo.Id, faixa.Ate, faixa.Competencia, doMes,
                    faixa.Tenant.BancoHorasPrazoMeses, relogio.Agora));
        }
    }

    public async Task<ExtratoBancoDto> ExtratoAsync(Guid? colaboradorId, EscopoEspelho nivel, CancellationToken ct)
    {
        var proprio = await escopo.ColaboradorDoUsuarioAsync(ct);
        var alvo = colaboradorId ?? proprio ?? throw new DomainException("Seu usuário não está ligado a um colaborador.", "sem_colaborador");
        await escopo.GarantirAcessoAsync(alvo, nivel, ct);
        var faixa = await espelho.FaixaAsync(null, ct);
        var c = await db.Colaboradores.AsNoTracking().FirstAsync(x => x.Id == alvo, ct);

        var movs = await db.MovimentosBanco.AsNoTracking().Where(m => m.ColaboradorId == alvo).ToListAsync(ct);
        var situacao = ExtratoBanco.Calcular(movs, faixa.Hoje);
        var autores = await Nomes(movs.Where(m => m.LancadoPor != null).Select(m => m.LancadoPor!.Value), ct);
        var saldo = 0;
        var linhas = movs.OrderBy(m => m.Data).ThenBy(m => m.Tipo == TipoMovimentoBanco.Apuracao ? 0 : 1).ThenBy(m => m.LancadoEm)
            .Select(m => new MovimentoBancoDto(m.Id, m.Tipo, m.Data, m.Minutos, saldo += m.Minutos, m.Descricao, m.CompetenciaFolha, m.Vencimento,
                m.LancadoPor is { } u ? autores.GetValueOrDefault(u) : null, m.LancadoEm))
            .Reverse().ToList();

        var participa = faixa.Tenant.BancoHorasAtivo && c.TipoVinculo == TipoVinculo.CLT;
        var (previa, compAberta) = participa ? await PreviaAsync(alvo, ct) : (0, null);
        return new ExtratoBancoDto(alvo, c.Nome, participa, situacao.Saldo, previa, compAberta, situacao.AVencer30Dias, situacao.Creditos, linhas);
    }

    public async Task<PainelBancoDto> PainelAsync(CancellationToken ct)
    {
        var faixa = await espelho.FaixaAsync(null, ct);
        var aberto = await PeriodoAbertoAsync(faixa, ct);
        var (colabs, espelhos, _) = await espelho.TodosAsync(aberto, ct);
        var movs = (await db.MovimentosBanco.AsNoTracking().ToListAsync(ct)).ToLookup(m => m.ColaboradorId);
        var equipes = await db.Equipes.AsNoTracking().ToDictionaryAsync(e => e.Id, e => e.Nome, ct);
        var compHoje = faixa.Competencia;

        var pessoas = colabs.Where(c => c.TipoVinculo == TipoVinculo.CLT && (faixa.Tenant.BancoHorasAtivo || movs[c.Id].Any()))
            .Select(c =>
            {
                var s = ExtratoBanco.Calcular(movs[c.Id], faixa.Hoje);
                return new LinhaPainelBanco(c.Id, c.Nome, c.EquipeId is { } e ? equipes.GetValueOrDefault(e) : null, s.Saldo,
                    espelhos.GetValueOrDefault(c.Id)?.Totais is { } tt ? SaldoDoMes(tt) : 0, s.AVencer30Dias,
                    s.Creditos.Where(x => x.Vencimento != null).Min(x => x.Vencimento),
                    -movs[c.Id].Where(m => m.CompetenciaFolha == compHoje && m.Tipo is TipoMovimentoBanco.Pagamento or TipoMovimentoBanco.Vencimento).Sum(m => m.Minutos));
            })
            .OrderByDescending(p => p.AVencer30Dias).ThenByDescending(p => Math.Abs(p.Saldo)).ToList();
        return new PainelBancoDto(faixa.Tenant.BancoHorasAtivo, faixa.Tenant.BancoHorasPrazoMeses, aberto.Competencia,
            pessoas.Sum(p => p.Saldo), pessoas.Sum(p => p.AVencer30Dias), pessoas);
    }

    public async Task<ExtratoBancoDto> LancarAsync(LancarBanco cmd, CancellationToken ct)
    {
        var faixa = await espelho.FaixaAsync(null, ct);
        var c = await db.Colaboradores.AsNoTracking().FirstOrDefaultAsync(x => x.Id == cmd.ColaboradorId, ct)
                ?? throw new DomainException("Colaborador não encontrado.", "nao_encontrado");
        if (cmd.CompetenciaFolha is { } comp && !System.Text.RegularExpressions.Regex.IsMatch(comp, @"^\d{4}-(0[1-9]|1[0-2])$"))
            throw new DomainException("Competência inválida (AAAA-MM).", "competencia_invalida");
        if (cmd.Tipo == TipoMovimentoBanco.Pagamento)
        {
            var saldo = ExtratoBanco.Calcular(await db.MovimentosBanco.AsNoTracking().Where(m => m.ColaboradorId == c.Id).ToListAsync(ct), faixa.Hoje).Saldo;
            if (cmd.Minutos > saldo)
                throw new DomainException($"O saldo do banco é {Hm(saldo)}: não dá para pagar {Hm(cmd.Minutos)}.", "saldo_insuficiente");
        }
        db.MovimentosBanco.Add(MovimentoBanco.Manual(c.Id, cmd.Tipo, faixa.Hoje, cmd.Minutos, cmd.Motivo, cmd.CompetenciaFolha, escopo.UsuarioId, relogio.Agora));
        await db.SaveChangesAsync(ct);
        return await ExtratoAsync(c.Id, EscopoEspelho.Todos, ct);
    }

    /// <summary>Rotina diária (empresa já assumida): crédito vencido e não compensado vira movimento de vencimento.</summary>
    public async Task<int> ProcessarVencimentosAsync(CancellationToken ct)
    {
        var faixa = await espelho.FaixaAsync(null, ct);
        var n = 0;
        foreach (var grupo in (await db.MovimentosBanco.AsNoTracking().ToListAsync(ct)).GroupBy(m => m.ColaboradorId))
        {
            foreach (var v in ExtratoBanco.Calcular(grupo, faixa.Hoje).Vencidos)
            {
                db.MovimentosBanco.Add(MovimentoBanco.Vencido(grupo.Key, v.Vencimento!.Value, v.Restante, v.Data.ToString("yyyy-MM"), relogio.Agora));
                n++;
            }
        }
        if (n > 0) await db.SaveChangesAsync(ct);
        return n;
    }

    // ---------- Apoio ----------

    /// <summary>Saldo do período ainda não fechado (o mais antigo em aberto), que entra no banco quando fechar.</summary>
    private async Task<(int, string?)> PreviaAsync(Guid colaboradorId, CancellationToken ct)
    {
        var faixa = await PeriodoAbertoAsync(await espelho.FaixaAsync(null, ct), ct);
        var e = await espelho.ObterAsync(colaboradorId, faixa.Competencia, EscopoEspelho.Todos, ct);
        return (e.Totais is { } t ? SaldoDoMes(t) : 0, faixa.Competencia);
    }

    /// <summary>A competência corrente, ou a anterior se ainda não foi fechada (o mês passado sem fechar é o que pesa).</summary>
    private async Task<FaixaApuracao> PeriodoAbertoAsync(FaixaApuracao atual, CancellationToken ct)
    {
        var anterior = await espelho.FaixaAsync(atual.PrimeiroDiaCompetencia.AddMonths(-1).ToString("yyyy-MM"), ct);
        var p = await espelho.PeriodoAsync(anterior, ct);
        return p is { Status: StatusPeriodo.Fechado } ? atual : anterior;
    }

    private async Task<Dictionary<Guid, string>> Nomes(IEnumerable<Guid> ids, CancellationToken ct)
    {
        var l = ids.Distinct().ToList();
        return await db.Usuarios.AsNoTracking().Where(u => l.Contains(u.Id)).ToDictionaryAsync(u => u.Id, u => u.Nome, ct);
    }

    /// <summary>O que o mês leva ao banco: as horas extras (crédito) mais o saldo da jornada normal, que já traz
    /// atrasos e faltas em horas (débito, depois dos abonos).</summary>
    public static int SaldoDoMes(Calculo.Ponto.TotaisApuracao t) => t.HeUtil + t.HeDescanso + t.Saldo;

    internal static string Hm(int min) => $"{(min < 0 ? "-" : "")}{Math.Abs(min) / 60}h{Math.Abs(min) % 60:00}";
}
