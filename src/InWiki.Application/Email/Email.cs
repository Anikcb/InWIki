using System.Threading.Channels;

namespace InWiki.Application.Email;

public sealed record EmailMessage(string To, string Subject, string TextBody, string HtmlBody);

/// <summary>Sends email. The API provides an SMTP version; tests use a fake.</summary>
public interface IEmailSender
{
    /// <summary>False when no mail server is set up. Then nothing can be sent.</summary>
    bool IsConfigured { get; }

    Task SendAsync(EmailMessage message, CancellationToken ct);
}

/// <summary>
/// Emails sent in the background. "Forgot password" uses it so the response comes back at once,
/// and doesn't take longer when the account exists (which would tell an attacker it does).
/// </summary>
public sealed class EmailQueue
{
    private readonly Channel<EmailMessage> channel = Channel.CreateUnbounded<EmailMessage>();

    public void Enqueue(EmailMessage message) => channel.Writer.TryWrite(message);

    public IAsyncEnumerable<EmailMessage> ReadAllAsync(CancellationToken ct) => channel.Reader.ReadAllAsync(ct);

    /// <summary>For tests: takes the next waiting email, if any.</summary>
    public bool TryTake(out EmailMessage? message) => channel.Reader.TryRead(out message);
}
