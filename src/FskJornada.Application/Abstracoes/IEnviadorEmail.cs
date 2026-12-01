namespace FskJornada.Application.Abstracoes;

public sealed record MensagemEmail(string Para, string NomePara, string Assunto, string Html, string Texto);

public interface IEnviadorEmail
{
    Task EnviarAsync(MensagemEmail mensagem, CancellationToken ct);
}

/// <summary>Endereço público do portal, usado para montar links (convite, redefinir senha).</summary>
public interface IConfiguracaoPortal
{
    string UrlBase { get; }
}
