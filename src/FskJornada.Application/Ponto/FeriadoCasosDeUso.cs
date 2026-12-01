using FskJornada.Application.Abstracoes;
using FskJornada.Domain.Comum;
using FskJornada.Domain.Ponto;
using Microsoft.EntityFrameworkCore;

namespace FskJornada.Application.Ponto;

/// <summary>Id nulo = nacional (calculado, não editável).</summary>
public sealed record FeriadoDto(Guid? Id, DateOnly Data, string Descricao, AbrangenciaFeriado Abrangencia, bool Recorrente,
                                Guid? EstabelecimentoId, string? Estabelecimento);

public sealed record SalvarFeriado(DateOnly Data, string Descricao, AbrangenciaFeriado Abrangencia, bool Recorrente, Guid? EstabelecimentoId);

public sealed class FeriadoCasosDeUso(IJornadaDbContext db)
{
    /// <summary>Nacionais do ano + os da empresa que caem nele, em ordem de data.</summary>
    public async Task<IReadOnlyList<FeriadoDto>> ListarAsync(int ano, Guid? estabelecimentoId, CancellationToken ct)
    {
        if (ano is < 2000 or > 2100) throw new DomainException("Ano fora do intervalo aceito.", "ano_invalido");
        var nomes = await db.Estabelecimentos.AsNoTracking().ToDictionaryAsync(e => e.Id, e => e.Nome, ct);
        var daEmpresa = await db.Feriados.AsNoTracking()
            .Where(f => f.Recorrente || f.Data.Year == ano)
            .Where(f => estabelecimentoId == null || f.EstabelecimentoId == null || f.EstabelecimentoId == estabelecimentoId)
            .ToListAsync(ct);

        return FeriadosNacionais.Do(ano)
            .Select(n => new FeriadoDto(null, n.Data, n.Descricao, AbrangenciaFeriado.Nacional, false, null, null))
            .Concat(daEmpresa.Select(f => (f, data: f.NoAno(ano))).Where(x => x.data is not null)
                .Select(x => new FeriadoDto(x.f.Id, x.data!.Value, x.f.Descricao, x.f.Abrangencia, x.f.Recorrente, x.f.EstabelecimentoId,
                    x.f.EstabelecimentoId is { } e ? nomes.GetValueOrDefault(e) : null)))
            .OrderBy(f => f.Data).ThenBy(f => f.Abrangencia)
            .ToList();
    }

    public async Task<FeriadoDto> CriarAsync(SalvarFeriado cmd, CancellationToken ct)
    {
        await ValidarAsync(cmd, null, ct);
        var f = new Feriado(cmd.Data, cmd.Descricao, cmd.Abrangencia, cmd.Recorrente, cmd.EstabelecimentoId);
        db.Feriados.Add(f);
        await db.SaveChangesAsync(ct);
        return await MapearAsync(f, ct);
    }

    public async Task<FeriadoDto> AtualizarAsync(Guid id, SalvarFeriado cmd, CancellationToken ct)
    {
        var f = await CarregarAsync(id, ct);
        await ValidarAsync(cmd, id, ct);
        f.Atualizar(cmd.Data, cmd.Descricao, cmd.Abrangencia, cmd.Recorrente, cmd.EstabelecimentoId);
        await db.SaveChangesAsync(ct);
        return await MapearAsync(f, ct);
    }

    public async Task ExcluirAsync(Guid id, CancellationToken ct)
    {
        db.Feriados.Remove(await CarregarAsync(id, ct));
        await db.SaveChangesAsync(ct);
    }

    private async Task ValidarAsync(SalvarFeriado cmd, Guid? id, CancellationToken ct)
    {
        if (cmd.EstabelecimentoId is { } e && !await db.Estabelecimentos.AnyAsync(x => x.Id == e, ct))
            throw new DomainException("Estabelecimento não encontrado.", "estabelecimento_inexistente");
        if (FeriadosNacionais.Do(cmd.Data.Year).Any(n => n.Data == cmd.Data))
            throw new DomainException("Essa data já é feriado nacional.", "feriado_duplicado");
        var mesmoDia = await db.Feriados.Where(f => f.Id != id && f.EstabelecimentoId == cmd.EstabelecimentoId)
            .AnyAsync(f => f.Recorrente || cmd.Recorrente
                ? f.Data.Month == cmd.Data.Month && f.Data.Day == cmd.Data.Day
                : f.Data == cmd.Data, ct);
        if (mesmoDia) throw new DomainException("Já existe um feriado nessa data.", "feriado_duplicado");
    }

    private async Task<Feriado> CarregarAsync(Guid id, CancellationToken ct) =>
        await db.Feriados.FirstOrDefaultAsync(x => x.Id == id, ct)
        ?? throw new DomainException("Feriado não encontrado.", "nao_encontrado");

    private async Task<FeriadoDto> MapearAsync(Feriado f, CancellationToken ct)
    {
        var nome = f.EstabelecimentoId is { } e
            ? await db.Estabelecimentos.Where(x => x.Id == e).Select(x => x.Nome).FirstOrDefaultAsync(ct) : null;
        return new FeriadoDto(f.Id, f.Data, f.Descricao, f.Abrangencia, f.Recorrente, f.EstabelecimentoId, nome);
    }
}
