using FskJornada.Application.Abstracoes;
using FskJornada.Domain.Comum;
using FskJornada.Domain.Ponto;
using Microsoft.EntityFrameworkCore;

namespace FskJornada.Application.Ponto;

public sealed record JornadaDiaDto(DayOfWeek DiaSemana, TimeOnly? Entrada, TimeOnly? SaidaAlmoco, TimeOnly? RetornoAlmoco,
                                   TimeOnly? Saida, bool Dsr, int MinutosPrevistos = 0);

public sealed record JornadaDto(
    Guid Id, string Nome, IReadOnlyList<JornadaDiaDto> Dias, int CargaSemanalMin, ParametrosJornada Parametros,
    int Colaboradores, bool Ativo);

public sealed record SalvarJornada(string Nome, IReadOnlyList<JornadaDiaDto> Dias, ParametrosJornada Parametros);

public sealed class JornadaCasosDeUso(IJornadaDbContext db)
{
    public async Task<IReadOnlyList<JornadaDto>> ListarAsync(CancellationToken ct)
    {
        var jornadas = await db.Jornadas.AsNoTracking().OrderBy(j => j.Nome).ToListAsync(ct);
        var uso = await db.Colaboradores.Where(c => c.Ativo && c.JornadaId != null)
            .GroupBy(c => c.JornadaId!.Value).Select(g => new { g.Key, Qtd = g.Count() })
            .ToDictionaryAsync(x => x.Key, x => x.Qtd, ct);
        return jornadas.Select(j => Mapear(j, uso.GetValueOrDefault(j.Id))).ToList();
    }

    public async Task<JornadaDto> CriarAsync(SalvarJornada cmd, CancellationToken ct)
    {
        var j = new Jornada(cmd.Nome, Dias(cmd), cmd.Parametros);
        db.Jornadas.Add(j);
        await db.SaveChangesAsync(ct);
        return Mapear(j, 0);
    }

    public async Task<JornadaDto> AtualizarAsync(Guid id, SalvarJornada cmd, CancellationToken ct)
    {
        var j = await CarregarAsync(id, ct);
        j.Definir(cmd.Nome, Dias(cmd), cmd.Parametros);
        await db.SaveChangesAsync(ct);
        return (await ListarAsync(ct)).First(x => x.Id == id);
    }

    public async Task DefinirAtivaAsync(Guid id, bool ativa, CancellationToken ct)
    {
        var j = await CarregarAsync(id, ct);
        if (!ativa && await db.Colaboradores.AnyAsync(c => c.JornadaId == id && c.Ativo, ct))
            throw new DomainException("Há colaboradores nesta jornada. Mude a jornada deles antes de desativar.", "jornada_em_uso");
        if (ativa) j.Reativar(); else j.Desativar();
        await db.SaveChangesAsync(ct);
    }

    private async Task<Jornada> CarregarAsync(Guid id, CancellationToken ct) =>
        await db.Jornadas.FirstOrDefaultAsync(x => x.Id == id, ct)
        ?? throw new DomainException("Jornada não encontrada.", "nao_encontrado");

    private static IEnumerable<JornadaDia> Dias(SalvarJornada cmd) =>
        (cmd.Dias ?? []).Select(d => new JornadaDia(d.DiaSemana, d.Entrada, d.SaidaAlmoco, d.RetornoAlmoco, d.Saida, d.Dsr));

    private static JornadaDto Mapear(Jornada j, int colaboradores) => new(
        j.Id, j.Nome,
        j.Dias.Select(d => new JornadaDiaDto(d.DiaSemana, d.Entrada, d.SaidaAlmoco, d.RetornoAlmoco, d.Saida, d.Dsr, d.MinutosPrevistos)).ToList(),
        j.CargaSemanalMin,
        new ParametrosJornada(j.ToleranciaMarcacaoMin, j.ToleranciaDiariaMin, j.ModoHoraExtra, j.HoraExtraApos,
            j.PercHeUtil, j.PercHeDomingoFeriado, j.NoturnoInicio, j.NoturnoFim, j.PercNoturno, j.UsaBancoHoras),
        colaboradores, j.Ativo);
}
