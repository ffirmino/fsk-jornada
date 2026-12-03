using System.Formats.Asn1;
using System.Security.Cryptography;
using System.Security.Cryptography.Pkcs;
using System.Security.Cryptography.X509Certificates;
using FskJornada.Application.Abstracoes;
using Microsoft.Extensions.Logging;

namespace FskJornada.Infrastructure.Fiscal;

public sealed class OpcoesAssinatura
{
    /// <summary>Certificado A1 (.pfx) em base64; alternativa a <see cref="Arquivo"/>.</summary>
    public string? Pfx { get; set; }
    /// <summary>Caminho do .pfx no servidor.</summary>
    public string? Arquivo { get; set; }
    public string? Senha { get; set; }
}

/// <summary>
/// CAdES-BES destacado com SHA-256: atributos assinados content-type, message-digest, signing-time e
/// signing-certificate-v2 (vincula o certificado à assinatura). Sem certificado configurado, gera um
/// autoassinado de teste a cada início do processo — vale para desenvolvimento, não para fiscalização.
/// </summary>
internal sealed class AssinadorDigital : IAssinadorDigital
{
    private static readonly Oid Sha256 = new("2.16.840.1.101.3.4.2.1");
    private const string OidSigningCertificateV2 = "1.2.840.113549.1.9.16.2.47";

    public AssinadorDigital(OpcoesAssinatura opcoes, ILogger<AssinadorDigital> log)
    {
        (Certificado, Cadeia) = Carregar(opcoes);
        var teste = opcoes.Pfx is not { Length: > 0 } && opcoes.Arquivo is not { Length: > 0 };
        if (teste) log.LogWarning("Assinatura: sem certificado configurado (Assinatura:Pfx/Arquivo). Usando um certificado de TESTE.");
        Info = new CertificadoInfo(
            Certificado.GetNameInfo(X509NameType.SimpleName, false), Certificado.GetNameInfo(X509NameType.SimpleName, true),
            new DateTimeOffset(Certificado.NotBefore.ToUniversalTime()), new DateTimeOffset(Certificado.NotAfter.ToUniversalTime()),
            !teste && (EhIcp(Certificado.Issuer) || Cadeia.Cast<X509Certificate2>().Any(c => EhIcp(c.Subject))),
            teste);
    }

    /// <summary>As ACs da ICP-Brasil têm O=ICP-Brasil no nome.</summary>
    private static bool EhIcp(string nome) => nome.Split(',').Any(p => p.Trim().Equals("O=ICP-Brasil", StringComparison.OrdinalIgnoreCase));

    internal X509Certificate2 Certificado { get; }
    internal X509Certificate2Collection Cadeia { get; }
    private CertificadoInfo Info { get; }
    CertificadoInfo IAssinadorDigital.Certificado => Info;

    public byte[] AssinarDestacado(byte[] dados)
    {
        var cms = new SignedCms(new ContentInfo(dados), detached: true);
        var signer = new CmsSigner(SubjectIdentifierType.IssuerAndSerialNumber, Certificado)
        {
            DigestAlgorithm = Sha256,
            IncludeOption = X509IncludeOption.EndCertOnly,
        };
        signer.Certificates.AddRange(Cadeia);
        signer.SignedAttributes.Add(new Pkcs9SigningTime(DateTime.UtcNow));
        signer.SignedAttributes.Add(new AsnEncodedData(OidSigningCertificateV2, SigningCertificateV2(Certificado)));
        cms.ComputeSignature(signer, silent: true);
        return cms.Encode();
    }

    /// <summary>SigningCertificateV2 ::= SEQUENCE { certs SEQUENCE OF ESSCertIDv2 } com SHA-256 (algoritmo padrão, omitido).</summary>
    private static byte[] SigningCertificateV2(X509Certificate2 cert)
    {
        var w = new AsnWriter(AsnEncodingRules.DER);
        using (w.PushSequence())
        using (w.PushSequence())
        using (w.PushSequence())
            w.WriteOctetString(SHA256.HashData(cert.RawData));
        return w.Encode();
    }

    private static (X509Certificate2, X509Certificate2Collection) Carregar(OpcoesAssinatura o)
    {
        byte[]? pfx = o.Pfx is { Length: > 0 } b64 ? Convert.FromBase64String(b64)
                    : o.Arquivo is { Length: > 0 } arq ? File.ReadAllBytes(arq) : null;
        if (pfx is not null)
        {
            var todos = X509CertificateLoader.LoadPkcs12Collection(pfx, o.Senha, X509KeyStorageFlags.EphemeralKeySet | X509KeyStorageFlags.Exportable);
            var principal = todos.FirstOrDefault(c => c.HasPrivateKey)
                            ?? throw new InvalidOperationException("O certificado de assinatura não tem chave privada.");
            var cadeia = new X509Certificate2Collection();
            foreach (var c in todos) if (!ReferenceEquals(c, principal)) cadeia.Add(c);
            return (principal, cadeia);
        }

        using var rsa = RSA.Create(2048);
        var req = new CertificateRequest("CN=FSK Jornada - certificado de TESTE (nao ICP-Brasil), O=FSK IT", rsa,
            HashAlgorithmName.SHA256, RSASignaturePadding.Pkcs1);
        req.CertificateExtensions.Add(new X509KeyUsageExtension(X509KeyUsageFlags.DigitalSignature | X509KeyUsageFlags.NonRepudiation, true));
        var cert = req.CreateSelfSigned(DateTimeOffset.UtcNow.AddMinutes(-5), DateTimeOffset.UtcNow.AddYears(2));
        // Recarrega para a chave ficar utilizável em qualquer plataforma.
        var recarregado = X509CertificateLoader.LoadPkcs12(cert.Export(X509ContentType.Pfx, ""), "", X509KeyStorageFlags.Exportable);
        return (recarregado, []);
    }
}
