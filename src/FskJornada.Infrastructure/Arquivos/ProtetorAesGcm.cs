using System.Security.Cryptography;
using FskJornada.Application.Abstracoes;

namespace FskJornada.Infrastructure.Arquivos;

/// <summary>
/// AES-256-GCM: cifra e autentica (arquivo alterado no disco não decifra). Formato: "FSK1" + nonce (12) + tag (16) + dados.
/// A chave vem de Selfie:Chave (32 bytes em Base64; gere com <c>openssl rand -base64 32</c>) e não fica no banco nem no storage.
/// </summary>
public sealed class ProtetorAesGcm : IProtetorArquivos
{
    private static readonly byte[] Cabecalho = "FSK1"u8.ToArray();
    private readonly byte[]? _chave;

    public ProtetorAesGcm(string? chaveBase64)
    {
        if (string.IsNullOrWhiteSpace(chaveBase64)) return;
        // Aceita Base64 comum e a variante de URL (- e _, sem "="), que alguns painéis geram.
        var b64 = chaveBase64.Trim().Replace('-', '+').Replace('_', '/');
        b64 = b64.PadRight(b64.Length + (4 - b64.Length % 4) % 4, '=');
        var chave = Convert.FromBase64String(b64);
        if (chave.Length != 32) throw new InvalidOperationException("Selfie:Chave precisa ter 32 bytes em Base64 (openssl rand -base64 32).");
        _chave = chave;
    }

    public bool Disponivel => _chave is not null;

    public byte[] Cifrar(byte[] conteudo)
    {
        var chave = _chave ?? throw new InvalidOperationException("Chave de cifra não configurada.");
        var saida = new byte[4 + 12 + 16 + conteudo.Length];
        Cabecalho.CopyTo(saida, 0);
        var nonce = saida.AsSpan(4, 12);
        RandomNumberGenerator.Fill(nonce);
        using var aes = new AesGcm(chave, 16);
        aes.Encrypt(nonce, conteudo, saida.AsSpan(32), saida.AsSpan(16, 16), Cabecalho);
        return saida;
    }

    public byte[] Decifrar(byte[] cifrado)
    {
        var chave = _chave ?? throw new InvalidOperationException("Chave de cifra não configurada.");
        if (cifrado.Length < 32 || !cifrado.AsSpan(0, 4).SequenceEqual(Cabecalho))
            throw new CryptographicException("Arquivo cifrado em formato desconhecido.");
        var dados = new byte[cifrado.Length - 32];
        using var aes = new AesGcm(chave, 16);
        aes.Decrypt(cifrado.AsSpan(4, 12), cifrado.AsSpan(32), cifrado.AsSpan(16, 16), dados, Cabecalho);
        return dados;
    }
}
