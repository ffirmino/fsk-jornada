using FskJornada.Application.Abstracoes;
using MailKit.Net.Smtp;
using MailKit.Security;
using Microsoft.Extensions.Logging;
using MimeKit;

namespace FskJornada.Infrastructure.Email;

public sealed class OpcoesEmail
{
    /// <summary>Vazio = não envia, só registra no log (útil sem servidor SMTP).</summary>
    public string Host { get; set; } = string.Empty;
    public int Porta { get; set; } = 587;
    public string? Usuario { get; set; }
    public string? Senha { get; set; }
    public bool UsarTls { get; set; } = true;
    public string Remetente { get; set; } = "nao-responda@fskjornada.local";
    public string NomeRemetente { get; set; } = "FSK Jornada";
}

internal sealed class EnviadorSmtp(OpcoesEmail opcoes) : IEnviadorEmail
{
    public async Task EnviarAsync(MensagemEmail m, CancellationToken ct)
    {
        var msg = new MimeMessage();
        msg.From.Add(new MailboxAddress(opcoes.NomeRemetente, opcoes.Remetente));
        msg.To.Add(new MailboxAddress(m.NomePara, m.Para));
        msg.Subject = m.Assunto;
        msg.Body = new BodyBuilder { HtmlBody = m.Html, TextBody = m.Texto }.ToMessageBody();

        using var smtp = new SmtpClient();
        await smtp.ConnectAsync(opcoes.Host, opcoes.Porta,
            opcoes.UsarTls ? SecureSocketOptions.StartTlsWhenAvailable : SecureSocketOptions.None, ct);
        if (!string.IsNullOrEmpty(opcoes.Usuario))
            await smtp.AuthenticateAsync(opcoes.Usuario, opcoes.Senha ?? string.Empty, ct);
        await smtp.SendAsync(msg, ct);
        await smtp.DisconnectAsync(true, ct);
    }
}

internal sealed class EnviadorSoLog(ILogger<EnviadorSoLog> log) : IEnviadorEmail
{
    public Task EnviarAsync(MensagemEmail m, CancellationToken ct)
    {
        log.LogWarning("E-mail NÃO enviado (Email:Host vazio). Para: {Para} | Assunto: {Assunto} | {Texto}", m.Para, m.Assunto, m.Texto);
        return Task.CompletedTask;
    }
}

internal sealed class ConfiguracaoPortal(string urlBase) : IConfiguracaoPortal
{
    public string UrlBase { get; } = urlBase;
}
