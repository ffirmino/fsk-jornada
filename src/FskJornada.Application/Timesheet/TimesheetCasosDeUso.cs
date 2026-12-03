using System.Globalization;
using System.Text;
using FskJornada.Application.Abstracoes;
using FskJornada.Application.Comum;
using FskJornada.Application.Ponto;
using FskJornada.Domain.Comum;
using FskJornada.Domain.Core;
using FskJornada.Domain.Ponto;
using FskJornada.Calculo.Ponto;
using FskJornada.Domain.Timesheet;
using Microsoft.EntityFrameworkCore;

namespace FskJornada.Application.Timesheet;

public sealed record ClienteDto(Guid Id, string Nome, string? Documento, bool Ativo, int Projetos);
public sealed record SalvarCliente(string Nome, string? Documento, bool Ativo = true);
public sealed record ProjetoDto(Guid Id, Guid ClienteId, string Cliente, string Nome, string? Codigo, bool Faturavel, bool Ativo);
public sealed record SalvarProjeto(Guid ClienteId, string Nome, string? Codigo, bool Faturavel, bool Ativo = true);

public sealed record SalvarLancamento(Guid ProjetoId, DateOnly Data, int Minutos, string Narrativa, bool? Faturavel = null);
public sealed record LancamentoDto(Guid Id, DateOnly Data, Guid ProjetoId, string Projeto, string? Codigo, string Cliente, int Minutos,
                                   string Narrativa, bool Faturavel, DateTimeOffset LancadoEm, DateTimeOffset? AlteradoEm, bool PodeEditar);

public sealed record DiaTimesheet(DateOnly Data, TipoDia Tipo, string? Feriado, int Trabalhado, int Lancado, SituacaoConciliacao Situacao,
                                  IReadOnlyList<LancamentoDto> Lancamentos);
public sealed record HorasProjeto(Guid ProjetoId, string Projeto, string? Codigo, string Cliente, int Minutos, int MinutosFaturaveis);

public sealed record TimesheetMesDto(
    string Competencia, DateOnly De, DateOnly Ate, Guid ColaboradorId, string Colaborador, bool Proprio, bool PeriodoFechado,
    int Trabalhado, int Lancado, int Faturavel, int DiasFaltaLancar, int DiasAcima, bool Conciliado,
    IReadOnlyList<DiaTimesheet> Dias, IReadOnlyList<HorasProjeto> PorProjeto);

public sealed record PessoaRelatorio(Guid ColaboradorId, string Colaborador, string? Equipe, int Trabalhado, int Lancado, int DiasFaltaLancar, int DiasAcima);
public sealed record ProjetoRelatorio(Guid ProjetoId, string Projeto, string? Codigo, string Cliente, int Minutos, int MinutosFaturaveis,
                                      IReadOnlyList<PessoaHoras> Pessoas);
public sealed record PessoaHoras(string Colaborador, int Minutos);
public sealed record RelatorioHorasDto(string Competencia, DateOnly De, DateOnly Ate, int Trabalhado, int Lancado, int Faturavel,
                                       IReadOnlyList<ProjetoRelatorio> Projetos, IReadOnlyList<PessoaRelatorio> Pessoas);

/// <summary>
/// Timesheet: cada pessoa distribui as horas trabalhadas do dia entre projetos, com a narrativa do que fez.
/// A jornada continua vindo do ponto: o mês é conciliado dia a dia com o trabalhado do espelho.
/// Período fechado trava os lançamentos daquele período, como trava os ajustes.
/// </summary>
public sealed class TimesheetCasosDeUso(
    IJornadaDbContext db, IRelogio relogio, EscopoColaboradores escopo, EspelhoCasosDeUso espelho, AjusteCasosDeUso ajustes)
{
    // ---------- Clientes e projetos ----------

    public async Task<IReadOnlyList<ClienteDto>> ClientesAsync(CancellationToken ct)
    {
        var contagem = await db.Projetos.AsNoTracking().GroupBy(p => p.ClienteId).Select(g => new { g.Key, Qtd = g.Count() })
            .ToDictionaryAsync(x => x.Key, x => x.Qtd, ct);
        return (await db.Clientes.AsNoTracking().OrderBy(c => c.Nome).ToListAsync(ct))
            .Select(c => new ClienteDto(c.Id, c.Nome, c.Documento, c.Ativo, contagem.GetValueOrDefault(c.Id))).ToList();
    }

    public async Task<ClienteDto> SalvarClienteAsync(Guid? id, SalvarCliente cmd, CancellationToken ct)
    {
        var nome = Garantir.Texto(cmd.Nome, "Nome do cliente", 120);
        if (await db.Clientes.AnyAsync(c => c.Id != id && c.Nome.ToLower() == nome.ToLower(), ct))
            throw new DomainException("Já existe um cliente com esse nome.", "cliente_duplicado");
        Cliente c;
        if (id is { } i) { c = await db.Clientes.FirstOrDefaultAsync(x => x.Id == i, ct) ?? throw NaoEncontrado("Cliente"); c.Alterar(nome, cmd.Documento); }
        else { c = new Cliente(nome, cmd.Documento); db.Clientes.Add(c); }
        c.DefinirAtivo(cmd.Ativo);
        await db.SaveChangesAsync(ct);
        return new ClienteDto(c.Id, c.Nome, c.Documento, c.Ativo, await db.Projetos.CountAsync(p => p.ClienteId == c.Id, ct));
    }

    public async Task<IReadOnlyList<ProjetoDto>> ProjetosAsync(bool apenasAtivos, CancellationToken ct)
    {
        var q = from p in db.Projetos.AsNoTracking()
                join c in db.Clientes.AsNoTracking() on p.ClienteId equals c.Id
                where !apenasAtivos || (p.Ativo && c.Ativo)
                orderby c.Nome, p.Nome
                select new ProjetoDto(p.Id, p.ClienteId, c.Nome, p.Nome, p.Codigo, p.Faturavel, p.Ativo);
        return await q.ToListAsync(ct);
    }

    public async Task<ProjetoDto> SalvarProjetoAsync(Guid? id, SalvarProjeto cmd, CancellationToken ct)
    {
        var cliente = await db.Clientes.AsNoTracking().FirstOrDefaultAsync(c => c.Id == cmd.ClienteId, ct) ?? throw NaoEncontrado("Cliente");
        var nome = Garantir.Texto(cmd.Nome, "Nome do projeto", 120);
        if (await db.Projetos.AnyAsync(p => p.Id != id && p.ClienteId == cmd.ClienteId && p.Nome.ToLower() == nome.ToLower(), ct))
            throw new DomainException("Esse cliente já tem um projeto com esse nome.", "projeto_duplicado");
        Projeto p;
        if (id is { } i) { p = await db.Projetos.FirstOrDefaultAsync(x => x.Id == i, ct) ?? throw NaoEncontrado("Projeto"); p.Alterar(cmd.ClienteId, nome, cmd.Codigo, cmd.Faturavel); }
        else { p = new Projeto(cmd.ClienteId, nome, cmd.Codigo, cmd.Faturavel); db.Projetos.Add(p); }
        p.DefinirAtivo(cmd.Ativo);
        await db.SaveChangesAsync(ct);
        return new ProjetoDto(p.Id, p.ClienteId, cliente.Nome, p.Nome, p.Codigo, p.Faturavel, p.Ativo);
    }

    // ---------- Mês de uma pessoa ----------

    /// <summary>Mês com o trabalhado do espelho e os lançamentos, dia a dia. Sem colaboradorId: o próprio.</summary>
    public async Task<TimesheetMesDto> MesAsync(Guid? colaboradorId, string? competencia, EscopoEspelho nivel, CancellationToken ct)
    {
        var proprio = await escopo.ColaboradorDoUsuarioAsync(ct);
        var e = await espelho.ObterAsync(colaboradorId, competencia, nivel, ct); // valida o escopo
        var alvo = e.Colaborador.ColaboradorId;
        var lancs = await LancamentosAsync([alvo], e.De, e.Ate, ct);
        var fechado = e.Periodo.Status == StatusPeriodo.Fechado;
        var podeEditar = alvo == proprio && !fechado;

        var dias = e.Dias.Select(d =>
        {
            var doDia = lancs.Where(l => l.ColaboradorId == alvo && l.Data == d.Data)
                .Select(l => Dto(l, podeEditar)).OrderBy(l => l.LancadoEm).ToList();
            var lancado = doDia.Sum(l => l.Minutos);
            return new DiaTimesheet(d.Data, d.Tipo, d.Feriado, d.MinutosTrabalhados, lancado,
                Conciliacao.Do(d.MinutosTrabalhados, lancado), doDia);
        }).ToList();

        var porProjeto = lancs.GroupBy(l => l.ProjetoId)
            .Select(g => new HorasProjeto(g.Key, g.First().Projeto, g.First().Codigo, g.First().Cliente, g.Sum(x => x.Minutos),
                g.Where(x => x.Faturavel).Sum(x => x.Minutos)))
            .OrderByDescending(p => p.Minutos).ToList();
        var faltam = dias.Count(d => d.Situacao == SituacaoConciliacao.FaltaLancar);
        var acima = dias.Count(d => d.Situacao == SituacaoConciliacao.AcimaDoTrabalhado);
        return new TimesheetMesDto(e.Competencia, e.De, e.Ate, alvo, e.Colaborador.Nome, alvo == proprio, fechado,
            dias.Sum(d => d.Trabalhado), dias.Sum(d => d.Lancado), lancs.Where(l => l.Faturavel).Sum(l => l.Minutos),
            faltam, acima, faltam == 0 && acima == 0, dias, porProjeto);
    }

    // ---------- Lançamentos ----------

    public async Task<LancamentoDto> LancarAsync(SalvarLancamento cmd, CancellationToken ct)
    {
        var colaborador = await ProprioAsync(ct);
        var (projeto, faixa) = await ValidarAsync(colaborador, null, cmd, ct);
        var l = new LancamentoHoras(colaborador.Id, projeto.Id, cmd.Data, cmd.Minutos, cmd.Narrativa, cmd.Faturavel ?? projeto.Faturavel,
            escopo.UsuarioId, relogio.Agora, faixa.Hoje);
        db.LancamentosHoras.Add(l);
        await db.SaveChangesAsync(ct);
        return (await LancamentosAsync([colaborador.Id], l.Data, l.Data, ct, l.Id)).Select(x => Dto(x, true)).Single();
    }

    public async Task<LancamentoDto> AlterarAsync(Guid id, SalvarLancamento cmd, CancellationToken ct)
    {
        var colaborador = await ProprioAsync(ct);
        var l = await db.LancamentosHoras.FirstOrDefaultAsync(x => x.Id == id && x.ColaboradorId == colaborador.Id, ct) ?? throw NaoEncontrado("Lançamento");
        await GarantirAbertoAsync(l.Data, ct); // a data antiga também não pode estar em período fechado
        var (projeto, faixa) = await ValidarAsync(colaborador, l, cmd, ct);
        l.Alterar(projeto.Id, cmd.Data, cmd.Minutos, cmd.Narrativa, cmd.Faturavel ?? projeto.Faturavel, relogio.Agora, faixa.Hoje);
        await db.SaveChangesAsync(ct);
        return (await LancamentosAsync([colaborador.Id], l.Data, l.Data, ct, l.Id)).Select(x => Dto(x, true)).Single();
    }

    public async Task ExcluirAsync(Guid id, CancellationToken ct)
    {
        var colaborador = await ProprioAsync(ct);
        var l = await db.LancamentosHoras.FirstOrDefaultAsync(x => x.Id == id && x.ColaboradorId == colaborador.Id, ct) ?? throw NaoEncontrado("Lançamento");
        await GarantirAbertoAsync(l.Data, ct);
        db.LancamentosHoras.Remove(l);
        await db.SaveChangesAsync(ct);
    }

    /// <summary>Copia os lançamentos de um dia para outro (o caso comum: o mesmo projeto a semana toda).</summary>
    public async Task<IReadOnlyList<LancamentoDto>> CopiarDiaAsync(DateOnly de, DateOnly para, CancellationToken ct)
    {
        var colaborador = await ProprioAsync(ct);
        var origem = await db.LancamentosHoras.AsNoTracking().Where(l => l.ColaboradorId == colaborador.Id && l.Data == de).ToListAsync(ct);
        if (origem.Count == 0) throw new DomainException("Não há lançamentos nesse dia para copiar.", "sem_lancamentos");
        if (await db.LancamentosHoras.AnyAsync(l => l.ColaboradorId == colaborador.Id && l.Data == para, ct))
            throw new DomainException("O dia de destino já tem lançamentos.", "dia_com_lancamentos");
        foreach (var o in origem)
        {
            var (projeto, faixa) = await ValidarAsync(colaborador, null, new SalvarLancamento(o.ProjetoId, para, o.Minutos, o.Narrativa, o.Faturavel), ct);
            db.LancamentosHoras.Add(new LancamentoHoras(colaborador.Id, projeto.Id, para, o.Minutos, o.Narrativa, o.Faturavel,
                escopo.UsuarioId, relogio.Agora, faixa.Hoje));
            await db.SaveChangesAsync(ct); // um por vez: a soma do dia é conferida a cada um
        }
        return (await LancamentosAsync([colaborador.Id], para, para, ct)).Select(x => Dto(x, true)).ToList();
    }

    // ---------- Relatório ----------

    /// <summary>Horas por projeto e conciliação por pessoa no mês (RH/Admin). <paramref name="clienteId"/> filtra.</summary>
    public async Task<RelatorioHorasDto> RelatorioAsync(string? competencia, Guid? clienteId, CancellationToken ct)
    {
        var faixa = await espelho.FaixaAsync(competencia, ct);
        var lancs = await LancamentosAsync(null, faixa.De, faixa.Ate, ct);
        if (clienteId is { } cid) lancs = lancs.Where(l => l.ClienteId == cid).ToList();

        var colabIds = lancs.Select(l => l.ColaboradorId).Distinct().ToList();
        var colabs = await db.Colaboradores.AsNoTracking()
            .Where(c => colabIds.Contains(c.Id) || (c.Ativo && c.DataAdmissao <= faixa.Ate)).ToListAsync(ct);
        var equipes = await db.Equipes.AsNoTracking().ToDictionaryAsync(e => e.Id, e => e.Nome, ct);
        var trabalhado = await TrabalhadoAsync(colabs, faixa, ct);

        var pessoas = colabs.Select(c =>
        {
            var dias = trabalhado.GetValueOrDefault(c.Id) ?? [];
            var porDia = lancs.Where(l => l.ColaboradorId == c.Id).GroupBy(l => l.Data).ToDictionary(g => g.Key, g => g.Sum(x => x.Minutos));
            var sit = dias.Select(d => Conciliacao.Do(d.Value, porDia.GetValueOrDefault(d.Key))).ToList();
            return new PessoaRelatorio(c.Id, c.Nome, c.EquipeId is { } e ? equipes.GetValueOrDefault(e) : null, dias.Values.Sum(), porDia.Values.Sum(),
                sit.Count(s => s == SituacaoConciliacao.FaltaLancar), sit.Count(s => s == SituacaoConciliacao.AcimaDoTrabalhado));
        })
            .Where(p => p.Trabalhado > 0 || p.Lancado > 0)
            .OrderByDescending(p => p.DiasFaltaLancar + p.DiasAcima).ThenBy(p => p.Colaborador).ToList();

        var nomes = colabs.ToDictionary(c => c.Id, c => c.Nome);
        var projetos = lancs.GroupBy(l => l.ProjetoId).Select(g => new ProjetoRelatorio(g.Key, g.First().Projeto, g.First().Codigo, g.First().Cliente,
                g.Sum(x => x.Minutos), g.Where(x => x.Faturavel).Sum(x => x.Minutos),
                g.GroupBy(x => x.ColaboradorId).Select(p => new PessoaHoras(nomes.GetValueOrDefault(p.Key, "?"), p.Sum(x => x.Minutos)))
                    .OrderByDescending(p => p.Minutos).ToList()))
            .OrderBy(p => p.Cliente).ThenByDescending(p => p.Minutos).ToList();

        return new RelatorioHorasDto(faixa.Competencia, faixa.De, faixa.Ate, pessoas.Sum(p => p.Trabalhado), lancs.Sum(l => l.Minutos),
            lancs.Where(l => l.Faturavel).Sum(l => l.Minutos), projetos, pessoas);
    }

    /// <summary>CSV (ponto e vírgula, UTF-8 com BOM: abre direto no Excel) com um lançamento por linha.</summary>
    public async Task<(byte[] Conteudo, string Nome)> CsvAsync(string? competencia, Guid? clienteId, CancellationToken ct)
    {
        var faixa = await espelho.FaixaAsync(competencia, ct);
        var lancs = await LancamentosAsync(null, faixa.De, faixa.Ate, ct);
        if (clienteId is { } cid) lancs = lancs.Where(l => l.ClienteId == cid).ToList();
        var ids = lancs.Select(l => l.ColaboradorId).Distinct().ToList();
        var nomes = await db.Colaboradores.AsNoTracking().Where(c => ids.Contains(c.Id)).ToDictionaryAsync(c => c.Id, c => c.Nome, ct);

        var sb = new StringBuilder("Data;Colaborador;Cliente;Projeto;Código;Horas;Horas (decimal);Faturável;Narrativa\r\n");
        foreach (var l in lancs.OrderBy(l => l.Data).ThenBy(l => nomes.GetValueOrDefault(l.ColaboradorId)))
            sb.Append(string.Join(';', l.Data.ToString("dd/MM/yyyy"), Csv(nomes.GetValueOrDefault(l.ColaboradorId, "?")), Csv(l.Cliente), Csv(l.Projeto),
                Csv(l.Codigo ?? ""), $"{l.Minutos / 60}:{l.Minutos % 60:00}", (l.Minutos / 60m).ToString("0.00", new CultureInfo("pt-BR")),
                l.Faturavel ? "Sim" : "Não", Csv(l.Narrativa))).Append("\r\n");
        return ([.. Encoding.UTF8.GetPreamble(), .. Encoding.UTF8.GetBytes(sb.ToString())], $"timesheet-{faixa.Competencia}.csv");
    }

    // ---------- Apoio ----------

    private sealed record Linha(Guid Id, Guid ColaboradorId, DateOnly Data, Guid ProjetoId, string Projeto, string? Codigo, Guid ClienteId,
                                string Cliente, int Minutos, string Narrativa, bool Faturavel, DateTimeOffset LancadoEm, DateTimeOffset? AlteradoEm);

    private async Task<List<Linha>> LancamentosAsync(IReadOnlyList<Guid>? colaboradores, DateOnly de, DateOnly ate, CancellationToken ct, Guid? id = null)
    {
        var q = from l in db.LancamentosHoras.AsNoTracking()
                join p in db.Projetos.AsNoTracking() on l.ProjetoId equals p.Id
                join c in db.Clientes.AsNoTracking() on p.ClienteId equals c.Id
                where l.Data >= de && l.Data <= ate
                select new { l, p, c };
        if (colaboradores is not null) q = q.Where(x => colaboradores.Contains(x.l.ColaboradorId));
        if (id is { } i) q = q.Where(x => x.l.Id == i);
        return (await q.ToListAsync(ct)).Select(x => new Linha(x.l.Id, x.l.ColaboradorId, x.l.Data, x.p.Id, x.p.Nome, x.p.Codigo, x.c.Id, x.c.Nome,
            x.l.Minutos, x.l.Narrativa, x.l.Faturavel, x.l.LancadoEm, x.l.AlteradoEm)).ToList();
    }

    private static LancamentoDto Dto(Linha l, bool podeEditar) =>
        new(l.Id, l.Data, l.ProjetoId, l.Projeto, l.Codigo, l.Cliente, l.Minutos, l.Narrativa, l.Faturavel, l.LancadoEm, l.AlteradoEm, podeEditar);

    /// <summary>Trabalhado por dia de cada pessoa (foto do espelho quando o período está fechado).</summary>
    private async Task<Dictionary<Guid, Dictionary<DateOnly, int>>> TrabalhadoAsync(List<Colaborador> colabs, FaixaApuracao faixa, CancellationToken ct)
    {
        var periodo = await espelho.PeriodoAsync(faixa, ct);
        var r = new Dictionary<Guid, Dictionary<DateOnly, int>>();
        var calcular = new List<Colaborador>();
        foreach (var c in colabs)
        {
            if (periodo is { Status: StatusPeriodo.Fechado } p && await espelho.FotoAsync(p, c.Id, ct) is { } foto)
                r[c.Id] = foto.Dias.ToDictionary(d => d.Data, d => d.MinutosTrabalhados);
            else calcular.Add(c);
        }
        if (calcular.Count > 0)
            foreach (var (id, e) in await espelho.CalcularAsync(calcular, faixa, EspelhoCasosDeUso.Info(periodo), ct))
                r[id] = e.Dias.ToDictionary(d => d.Data, d => d.MinutosTrabalhados);
        return r;
    }

    private async Task<Colaborador> ProprioAsync(CancellationToken ct)
    {
        var id = await escopo.ColaboradorDoUsuarioAsync(ct)
                 ?? throw new DomainException("Seu usuário não está ligado a um colaborador. Peça ao RH para fazer o vínculo.", "sem_colaborador");
        return await db.Colaboradores.AsNoTracking().FirstAsync(c => c.Id == id, ct);
    }

    private async Task<(Projeto, FaixaApuracao)> ValidarAsync(Colaborador c, LancamentoHoras? atual, SalvarLancamento cmd, CancellationToken ct)
    {
        var faixa = await espelho.FaixaAsync(null, ct);
        var projeto = await db.Projetos.AsNoTracking().FirstOrDefaultAsync(p => p.Id == cmd.ProjetoId, ct) ?? throw NaoEncontrado("Projeto");
        var mudouProjeto = atual?.ProjetoId != projeto.Id;
        if (mudouProjeto && (!projeto.Ativo || !await db.Clientes.AnyAsync(x => x.Id == projeto.ClienteId && x.Ativo, ct)))
            throw new DomainException("Esse projeto está inativo.", "projeto_inativo");
        if (cmd.Data < c.DataAdmissao || (c.DataDesligamento is { } d && cmd.Data > d))
            throw new DomainException("A data está fora do seu vínculo com a empresa.", "fora_do_vinculo");
        await GarantirAbertoAsync(cmd.Data, ct, faixa.Tenant);
        var noDia = await db.LancamentosHoras.Where(l => l.ColaboradorId == c.Id && l.Data == cmd.Data && l.Id != (atual == null ? Guid.Empty : atual.Id))
            .SumAsync(l => l.Minutos, ct);
        if (noDia + cmd.Minutos > 24 * 60)
            throw new DomainException("A soma do dia passaria de 24 horas.", "dia_acima_24h");
        return (projeto, faixa);
    }

    private async Task GarantirAbertoAsync(DateOnly data, CancellationToken ct, Tenant? tenant = null)
    {
        tenant ??= (await espelho.FaixaAsync(null, ct)).Tenant;
        if (await ajustes.PeriodoDaDataAsync(data, tenant, ct) is { Status: StatusPeriodo.Fechado })
            throw new DomainException("O período desse dia está fechado: os lançamentos ficam travados.", "periodo_fechado");
    }

    private static string Csv(string s) => s.Contains(';') || s.Contains('"') || s.Contains('\n') ? $"\"{s.Replace("\"", "\"\"")}\"" : s;

    private static DomainException NaoEncontrado(string o) => new($"{o} não encontrado.", "nao_encontrado");
}
