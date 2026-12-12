using InWiki.Application.Email;
using InWiki.Core;
using MailKit.Security;
using Microsoft.Extensions.Options;
using MimeKit;
using MailKitSmtpClient = MailKit.Net.Smtp.SmtpClient;

namespace InWiki.Api.Services;

/// <summary>Sends email through the company's mail server (InWiki:Smtp settings), using MailKit.</summary>
public sealed class SmtpEmailSender(IOptions<InWikiOptions> options) : IEmailSender
{
    private SmtpOptions Smtp => options.Value.Smtp;

    public bool IsConfigured => !string.IsNullOrWhiteSpace(Smtp.Host);

    public async Task SendAsync(EmailMessage message, CancellationToken ct)
    {
        if (!IsConfigured) throw new InvalidOperationException("Email isn't set up (InWiki:Smtp:Host is empty).");

        var smtp = Smtp;
        var from = string.IsNullOrWhiteSpace(smtp.From) ? smtp.Username : smtp.From;
        if (string.IsNullOrWhiteSpace(from)) throw new InvalidOperationException("Set InWiki:Smtp:From to the sender address.");

        var mail = new MimeMessage();
        mail.From.Add(MailboxAddress.Parse(from));
        mail.To.Add(MailboxAddress.Parse(message.To));
        mail.Subject = message.Subject;
        mail.Body = new BodyBuilder { TextBody = message.TextBody, HtmlBody = message.HtmlBody }.ToMessageBody();

        if (!Enum.TryParse<SecureSocketOptions>(smtp.Security, ignoreCase: true, out var security))
            throw new InvalidOperationException("InWiki:Smtp:Security must be Auto, StartTls, SslOnConnect or None.");

        using var client = new MailKitSmtpClient { Timeout = 30_000 };
        await client.ConnectAsync(smtp.Host, smtp.Port, security, ct);
        if (!string.IsNullOrEmpty(smtp.Username))
        {
            await client.AuthenticateAsync(smtp.Username, smtp.Password, ct);
        }
        await client.SendAsync(new MailKit.SendRequest(mail), ct);
        await client.DisconnectAsync(quit: true, ct);
    }
}
