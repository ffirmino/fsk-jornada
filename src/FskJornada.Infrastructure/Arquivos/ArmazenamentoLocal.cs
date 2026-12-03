using FskJornada.Application.Abstracoes;

namespace FskJornada.Infrastructure.Arquivos;

/// <summary>Anexos numa pasta do servidor (dev e piloto). Troca por bucket (S3/Blob) sem mexer na aplicação.</summary>
internal sealed class ArmazenamentoLocal(string raiz) : IArmazenamentoArquivos
{
    private readonly string _raiz = Path.GetFullPath(raiz);

    public async Task<string> SalvarAsync(string caminhoRelativo, Stream conteudo, CancellationToken ct)
    {
        var destino = Resolver(caminhoRelativo);
        Directory.CreateDirectory(Path.GetDirectoryName(destino)!);
        await using var f = new FileStream(destino, FileMode.Create, FileAccess.Write, FileShare.None);
        await conteudo.CopyToAsync(f, ct);
        return caminhoRelativo;
    }

    public Task<Stream?> AbrirAsync(string caminhoRelativo, CancellationToken ct)
    {
        var origem = Resolver(caminhoRelativo);
        return Task.FromResult<Stream?>(File.Exists(origem) ? File.OpenRead(origem) : null);
    }

    public Task ApagarAsync(string caminhoRelativo, CancellationToken ct)
    {
        var alvo = Resolver(caminhoRelativo);
        if (File.Exists(alvo)) File.Delete(alvo);
        return Task.CompletedTask;
    }

    /// <summary>Nunca sai da pasta raiz, mesmo com "..".</summary>
    private string Resolver(string relativo)
    {
        var cheio = Path.GetFullPath(Path.Combine(_raiz, relativo));
        if (!cheio.StartsWith(_raiz + Path.DirectorySeparatorChar, StringComparison.Ordinal))
            throw new InvalidOperationException("Caminho de anexo inválido.");
        return cheio;
    }
}
