using FskJornada.Application.Abstracoes;
using FskJornada.Domain.Comum;
using FskJornada.Domain.Core;
using FskJornada.Domain.Ponto;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;

namespace FskJornada.Application.Ponto;

public sealed record ConfiguracaoSelfieDto(ModoSelfie Modo, int RetencaoDias, bool Disponivel);
public sealed record ConfigurarSelfie(ModoSelfie Modo, int RetencaoDias);

/// <summary>
/// Selfie da marcação: configuração por empresa, abertura da foto (só o próprio colaborador e quem vê o espelho dele;
/// cada abertura fica registrada) e o expurgo pela retenção.
/// </summary>
public sealed class SelfieCasosDeUso(
    IJornadaDbContext db, IContextoExecucao contexto, IRelogio relogio, EscopoColaboradores escopo,
    IArmazenamentoArquivos arquivos, IProtetorArquivos protetor, ILogger<SelfieCasosDeUso> log)
{
    public async Task<ConfiguracaoSelfieDto> ConfiguracaoAsync(CancellationToken ct)
    {
        var t = await TenantAsync(asNoTracking: true, ct);
        return new(t.SelfieModo, t.SelfieRetencaoDias, protetor.Disponivel);
    }

    public async Task<ConfiguracaoSelfieDto> ConfigurarAsync(ConfigurarSelfie cmd, CancellationToken ct)
    {
        if (cmd.Modo != ModoSelfie.Desligada && !protetor.Disponivel)
            throw new DomainException("Falta a chave de cifra das selfies no servidor (Selfie:Chave).", "selfie_indisponivel");
        var t = await TenantAsync(asNoTracking: false, ct);
        t.ConfigurarSelfie(cmd.Modo, cmd.RetencaoDias);
        await db.SaveChangesAsync(ct);
        return new(t.SelfieModo, t.SelfieRetencaoDias, protetor.Disponivel);
    }

    /// <summary>Devolve a foto decifrada e registra o acesso. Quem não pode ver recebe "não encontrada" (não revela que existe).</summary>
    public async Task<(byte[] Conteudo, string Tipo)> AbrirAsync(Guid marcacaoId, EscopoEspelho escopoEspelho, CancellationToken ct)
    {
        var s = await db.Selfies.AsNoTracking().FirstOrDefaultAsync(x => x.MarcacaoId == marcacaoId, ct) ?? throw NaoEncontrada();
        var proprio = await escopo.ColaboradorDoUsuarioAsync(ct) == s.ColaboradorId;
        if (!proprio && !await escopo.GereAsync(s.ColaboradorId, escopoEspelho, ct)) throw NaoEncontrada();
        if (!s.Disponivel)
            throw new DomainException($"A foto foi apagada em {s.ExpurgadaEm:dd/MM/yyyy} pelo prazo de retenção da empresa.", "selfie_expurgada");

        await using var arq = await arquivos.AbrirAsync(s.Caminho, ct) ?? throw new DomainException("Arquivo da selfie não encontrado.", "selfie_sumiu");
        using var m = new MemoryStream();
        await arq.CopyToAsync(m, ct);
        var conteudo = protetor.Decifrar(m.ToArray());

        db.AcessosSelfie.Add(new AcessoSelfie(s.Id, escopo.UsuarioId, contexto.Ip, relogio.Agora));
        await db.SaveChangesAsync(ct);
        return (conteudo, conteudo[0] == 0x89 ? "image/png" : "image/jpeg");
    }

    /// <summary>Apaga os arquivos mais velhos que a retenção da empresa (rotina diária, com a empresa já assumida).</summary>
    public async Task<int> ExpurgarAsync(CancellationToken ct)
    {
        var t = await TenantAsync(asNoTracking: true, ct);
        var limite = relogio.Agora.AddDays(-t.SelfieRetencaoDias);
        var vencidas = await db.Selfies.Where(s => s.ExpurgadaEm == null && s.CriadaEm < limite).OrderBy(s => s.CriadaEm).Take(2000).ToListAsync(ct);
        foreach (var s in vencidas)
        {
            try
            {
                await arquivos.ApagarAsync(s.Caminho, ct);
                s.Expurgar(relogio.Agora);
            }
            catch (Exception e) when (!ct.IsCancellationRequested) { log.LogWarning(e, "Falha ao apagar a selfie {Id}", s.Id); }
        }
        await db.SaveChangesAsync(ct);
        return vencidas.Count(s => !s.Disponivel);
    }

    private async Task<Tenant> TenantAsync(bool asNoTracking, CancellationToken ct)
    {
        var id = contexto.TenantId ?? throw new TenantNaoInformadoException();
        var q = asNoTracking ? db.Tenants.AsNoTracking() : db.Tenants;
        return await q.FirstAsync(t => t.Id == id, ct);
    }

    private static DomainException NaoEncontrada() => new("Selfie não encontrada.", "nao_encontrado");
}
