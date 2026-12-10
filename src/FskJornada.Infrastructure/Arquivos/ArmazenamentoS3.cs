using System.Net;
using Amazon.Runtime;
using Amazon.S3;
using Amazon.S3.Model;
using FskJornada.Application.Abstracoes;

namespace FskJornada.Infrastructure.Arquivos;

/// <summary>Configuração de Armazenamento:S3. Serve para Cloudflare R2, AWS S3 e MinIO.</summary>
public sealed class OpcoesArmazenamentoS3
{
    /// <summary>Endereço do serviço. R2: https://&lt;id-da-conta&gt;.r2.cloudflarestorage.com. Vazio = AWS S3 da <see cref="Regiao"/>.</summary>
    public string? Endpoint { get; set; }
    public string Bucket { get; set; } = string.Empty;
    /// <summary>R2 usa "auto".</summary>
    public string Regiao { get; set; } = "auto";
    public string ChaveAcesso { get; set; } = string.Empty;
    public string ChaveSecreta { get; set; } = string.Empty;
    /// <summary>Pasta dentro do bucket (ex.: "producao/"). Permite dividir um bucket entre ambientes.</summary>
    public string? Prefixo { get; set; }
}

/// <summary>
/// Anexos num bucket S3-compatível. Necessário onde o disco do servidor é efêmero (Render gratuito, contêineres
/// sem volume). O conteúdo continua do jeito que a aplicação grava: selfies já chegam cifradas (AES-GCM).
/// </summary>
internal sealed class ArmazenamentoS3 : IArmazenamentoArquivos, IDisposable
{
    private readonly AmazonS3Client _s3;
    private readonly string _bucket;
    private readonly string _prefixo;
    private readonly bool _https;

    public ArmazenamentoS3(OpcoesArmazenamentoS3 o)
    {
        if (string.IsNullOrWhiteSpace(o.Bucket) || string.IsNullOrWhiteSpace(o.ChaveAcesso) || string.IsNullOrWhiteSpace(o.ChaveSecreta))
            throw new InvalidOperationException("Armazenamento:S3 precisa de Bucket, ChaveAcesso e ChaveSecreta.");

        var cfg = new AmazonS3Config
        {
            // R2 e MinIO não implementam os checksums CRC que o SDK manda por padrão desde a versão 4.
            RequestChecksumCalculation = RequestChecksumCalculation.WHEN_REQUIRED,
            ResponseChecksumValidation = ResponseChecksumValidation.WHEN_REQUIRED,
            Timeout = TimeSpan.FromSeconds(60),
            MaxErrorRetry = 3,
        };
        if (!string.IsNullOrWhiteSpace(o.Endpoint))
        {
            cfg.ServiceURL = o.Endpoint.TrimEnd('/');
            cfg.ForcePathStyle = true;
            cfg.AuthenticationRegion = o.Regiao;
        }
        else cfg.RegionEndpoint = Amazon.RegionEndpoint.GetBySystemName(o.Regiao);

        _https = cfg.ServiceURL is null || cfg.ServiceURL.StartsWith("https://", StringComparison.OrdinalIgnoreCase);
        _s3 = new AmazonS3Client(new BasicAWSCredentials(o.ChaveAcesso, o.ChaveSecreta), cfg);
        _bucket = o.Bucket;
        _prefixo = string.IsNullOrWhiteSpace(o.Prefixo) ? "" : o.Prefixo.Trim('/') + "/";
    }

    public async Task<string> SalvarAsync(string caminhoRelativo, Stream conteudo, CancellationToken ct)
    {
        // O SDK precisa do tamanho; uploads chegam como stream sem Length às vezes (limite de 8 MB no proxy).
        Stream corpo = conteudo;
        MemoryStream? copia = null;
        if (!conteudo.CanSeek)
        {
            copia = new MemoryStream();
            await conteudo.CopyToAsync(copia, ct);
            copia.Position = 0;
            corpo = copia;
        }
        try
        {
            await _s3.PutObjectAsync(new PutObjectRequest
            {
                BucketName = _bucket,
                Key = Chave(caminhoRelativo),
                InputStream = corpo,
                AutoCloseStream = false,
                ContentType = "application/octet-stream",
                UseChunkEncoding = false,
                // Com HTTPS o TLS já protege o corpo; assinar o payload obrigaria a ler o stream duas vezes.
                DisablePayloadSigning = _https,
            }, ct);
        }
        finally
        {
            if (copia is not null) await copia.DisposeAsync();
        }
        return caminhoRelativo;
    }

    public async Task<Stream?> AbrirAsync(string caminhoRelativo, CancellationToken ct)
    {
        try
        {
            using var r = await _s3.GetObjectAsync(_bucket, Chave(caminhoRelativo), ct);
            // Em memória: quem lê (PDF, assinatura, zip) usa Length e Seek. Anexos têm no máximo alguns MB.
            var ms = new MemoryStream();
            await r.ResponseStream.CopyToAsync(ms, ct);
            ms.Position = 0;
            return ms;
        }
        catch (AmazonS3Exception e) when (e.StatusCode == HttpStatusCode.NotFound)
        {
            return null;
        }
    }

    public async Task ApagarAsync(string caminhoRelativo, CancellationToken ct)
    {
        try
        {
            await _s3.DeleteObjectAsync(_bucket, Chave(caminhoRelativo), ct);
        }
        catch (AmazonS3Exception e) when (e.StatusCode == HttpStatusCode.NotFound)
        {
            // Já não existe: não é erro (mesmo contrato do armazenamento local).
        }
    }

    /// <summary>Mesma regra do armazenamento local: nada de ".." nem caminho absoluto.</summary>
    internal string Chave(string relativo)
    {
        var partes = relativo.Replace('\\', '/').Split('/', StringSplitOptions.RemoveEmptyEntries);
        if (partes.Length == 0 || partes.Any(p => p is "." or ".."))
            throw new InvalidOperationException("Caminho de anexo inválido.");
        return _prefixo + string.Join('/', partes);
    }

    public void Dispose() => _s3.Dispose();
}
