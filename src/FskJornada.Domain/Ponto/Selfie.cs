using FskJornada.Domain.Comum;

namespace FskJornada.Domain.Ponto;

/// <summary>
/// Foto tirada no app no momento da marcação. Dado pessoal (LGPD): o arquivo fica cifrado no storage, cada abertura
/// é registrada em <see cref="AcessoSelfie"/> e, passado o prazo de retenção da empresa, o arquivo é apagado
/// (o registro e o hash ficam, para a cadeia da marcação continuar conferível).
/// </summary>
public class SelfieMarcacao : EntidadeDoTenant
{
    public const int TamanhoMaximo = 400 * 1024;

    private SelfieMarcacao() { }

    public SelfieMarcacao(Guid tenantId, Guid marcacaoId, Guid colaboradorId, string caminho, int tamanho, string hash, DateTimeOffset agora)
    {
        TenantId = tenantId;
        MarcacaoId = marcacaoId;
        ColaboradorId = colaboradorId;
        Caminho = caminho;
        Tamanho = tamanho;
        Hash = hash;
        CriadaEm = agora;
    }

    public Guid MarcacaoId { get; private set; }
    public Guid ColaboradorId { get; private set; }
    public string Caminho { get; private set; } = null!;
    public int Tamanho { get; private set; }
    /// <summary>SHA-256 (hex) da imagem original (antes de cifrar) — o mesmo gravado na marcação.</summary>
    public string Hash { get; private set; } = null!;
    public DateTimeOffset CriadaEm { get; private set; }
    public DateTimeOffset? ExpurgadaEm { get; private set; }

    public bool Disponivel => ExpurgadaEm is null;

    public void Expurgar(DateTimeOffset agora) => ExpurgadaEm ??= agora;

    /// <summary>Valida o arquivo recebido: JPEG ou PNG, até 400 KB.</summary>
    public static void Validar(byte[] conteudo)
    {
        if (conteudo.Length == 0 || conteudo.Length > TamanhoMaximo)
            throw new DomainException("A selfie precisa ter até 400 KB.", "selfie_tamanho");
        var jpeg = conteudo.Length > 3 && conteudo[0] == 0xFF && conteudo[1] == 0xD8 && conteudo[2] == 0xFF;
        var png = conteudo.Length > 8 && conteudo[0] == 0x89 && conteudo[1] == 0x50 && conteudo[2] == 0x4E && conteudo[3] == 0x47;
        if (!jpeg && !png) throw new DomainException("A selfie precisa ser JPEG ou PNG.", "selfie_formato");
    }
}

/// <summary>Quem abriu qual selfie e quando (LGPD: todo acesso a selfie é auditado).</summary>
public class AcessoSelfie : EntidadeDoTenant
{
    private AcessoSelfie() { }

    public AcessoSelfie(Guid selfieId, Guid usuarioId, string? ip, DateTimeOffset em)
    {
        SelfieId = selfieId;
        UsuarioId = usuarioId;
        Ip = ip;
        Em = em;
    }

    public Guid SelfieId { get; private set; }
    public Guid UsuarioId { get; private set; }
    public string? Ip { get; private set; }
    public DateTimeOffset Em { get; private set; }
}
