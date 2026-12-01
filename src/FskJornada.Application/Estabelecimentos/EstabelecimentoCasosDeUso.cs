using FskJornada.Application.Abstracoes;
using FskJornada.Domain.Core;
using Microsoft.EntityFrameworkCore;

namespace FskJornada.Application.Estabelecimentos;

public sealed record EstabelecimentoDto(
    Guid Id, string Nome, TipoDocumentoEstabelecimento TipoDocumento, string Documento,
    string? Endereco, decimal? Latitude, decimal? Longitude, int RaioMetros, bool Ativo);

public sealed record CriarEstabelecimento(
    string Nome, TipoDocumentoEstabelecimento TipoDocumento, string Documento,
    string? Endereco = null, decimal? Latitude = null, decimal? Longitude = null, int? RaioMetros = null);

/// <summary>Primeiro cadastro de ponta a ponta: serve de molde para os demais do bloco 2.</summary>
public sealed class EstabelecimentoCasosDeUso(IJornadaDbContext db, IContextoExecucao contexto)
{
    public async Task<EstabelecimentoDto> CriarAsync(CriarEstabelecimento cmd, CancellationToken ct)
    {
        if (contexto.TenantId is null) throw new TenantNaoInformadoException();

        var e = new Estabelecimento(cmd.Nome, cmd.TipoDocumento, cmd.Documento);
        e.DefinirEndereco(cmd.Endereco);
        if (cmd.Latitude is { } lat && cmd.Longitude is { } lon)
            e.DefinirCerca(lat, lon, cmd.RaioMetros ?? 200);

        db.Estabelecimentos.Add(e);
        await db.SaveChangesAsync(ct);
        return Mapear(e);
    }

    public async Task<EstabelecimentoDto> AtualizarAsync(Guid id, CriarEstabelecimento cmd, CancellationToken ct)
    {
        var e = await db.Estabelecimentos.FirstOrDefaultAsync(x => x.Id == id, ct)
                ?? throw new Domain.Comum.DomainException("Estabelecimento não encontrado.", "nao_encontrado");
        e.Renomear(cmd.Nome);
        e.DefinirEndereco(cmd.Endereco);
        if (cmd.Latitude is { } lat && cmd.Longitude is { } lon) e.DefinirCerca(lat, lon, cmd.RaioMetros ?? e.RaioMetros);
        else e.RemoverCerca();
        await db.SaveChangesAsync(ct);
        return Mapear(e);
    }

    public async Task<IReadOnlyList<EstabelecimentoDto>> ListarAsync(CancellationToken ct) =>
        (await db.Estabelecimentos.AsNoTracking().OrderBy(e => e.Nome).ToListAsync(ct))
        .Select(Mapear).ToList();

    public async Task<EstabelecimentoDto?> ObterAsync(Guid id, CancellationToken ct)
    {
        var e = await db.Estabelecimentos.AsNoTracking().FirstOrDefaultAsync(x => x.Id == id, ct);
        return e is null ? null : Mapear(e);
    }

    private static EstabelecimentoDto Mapear(Estabelecimento e) =>
        new(e.Id, e.Nome, e.TipoDocumento, e.Documento, e.Endereco, e.Latitude, e.Longitude, e.RaioMetros, e.Ativo);
}
