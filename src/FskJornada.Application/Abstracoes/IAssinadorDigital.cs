namespace FskJornada.Application.Abstracoes;

/// <summary>Certificado usado nas assinaturas (AFD, AEJ e comprovante).</summary>
public sealed record CertificadoInfo(string Titular, string Emissor, DateTimeOffset ValidoDe, DateTimeOffset ValidoAte, bool IcpBrasil, bool Teste);

/// <summary>
/// Assinatura eletrônica dos arquivos da Portaria 671: CAdES em .p7s destacado (AFD e AEJ) e PAdES no comprovante.
/// Em produção o certificado é ICP-Brasil (A1 do desenvolvedor ou do empregador); sem ele, um certificado de teste.
/// </summary>
public interface IAssinadorDigital
{
    CertificadoInfo Certificado { get; }

    /// <summary>CMS/CAdES destacado (conteúdo do arquivo .p7s).</summary>
    byte[] AssinarDestacado(byte[] dados);
}

/// <summary>Dados do Comprovante de Registro de Ponto do Trabalhador (art. 79 da Portaria 671).</summary>
public sealed record DadosComprovante(
    string Empregador, string DocumentoEmpregador, string? CaepfOuCno, string Local, string NumeroInpi, string Programa,
    string Trabalhador, string Cpf, DateTimeOffset DataHora, DateTimeOffset Gravacao, string Fuso, long Nsr, string Hash, bool Offline);

/// <summary>Gera o comprovante em PDF, assinado em PAdES.</summary>
public interface IGeradorComprovante
{
    Task<byte[]> GerarAsync(DadosComprovante dados, CancellationToken ct);
}

/// <summary>Espelhos de ponto do mês num PDF só (uma página por pessoa), assinado em PAdES.</summary>
public interface IGeradorEspelhoPdf
{
    Task<byte[]> GerarAsync(IReadOnlyList<Ponto.EspelhoDto> espelhos, CancellationToken ct);
}
