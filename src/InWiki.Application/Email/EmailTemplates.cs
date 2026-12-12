using System.Net;

namespace InWiki.Application.Email;

/// <summary>The text of the emails InWiki sends. Each has a plain text and an HTML version.</summary>
internal static class EmailTemplates
{
    public static EmailMessage Invitation(string to, string name, string invitedBy, string link, TimeSpan validFor) => Build(
        to,
        subject: $"{invitedBy} invited you to InWiki",
        greeting: $"Hi {name},",
        lines:
        [
            $"{invitedBy} invited you to InWiki, your company’s knowledge base. Ask questions and get answers from your company’s documents.",
            "To start, choose your password:",
        ],
        buttonText: "Choose your password",
        link: link,
        footer: $"This link works once and expires in {Describe(validFor)}. If it has expired, ask your InWiki admin to send a new invitation.");

    public static EmailMessage PasswordReset(string to, string name, string link, TimeSpan validFor) => Build(
        to,
        subject: "Reset your InWiki password",
        greeting: $"Hi {name},",
        lines: ["Someone asked to reset the password of your InWiki account. To choose a new password, open this link:"],
        buttonText: "Choose a new password",
        link: link,
        footer: $"This link works once and expires in {Describe(validFor)}. If you didn’t ask for this, you can ignore this email: your password stays the same.");

    private static EmailMessage Build(string to, string subject, string greeting, string[] lines, string buttonText, string link, string footer)
    {
        var text = string.Join("\n\n", [greeting, .. lines, link, footer]);

        static string E(string value) => WebUtility.HtmlEncode(value);
        var paragraphs = string.Concat(lines.Select(line => $"<p>{E(line)}</p>"));
        var html = $"""
            <!DOCTYPE html>
            <html><body style="margin:0;padding:24px;background:#fdf8f3;font-family:Arial,sans-serif;color:#1c1917;font-size:15px;line-height:1.5">
              <div style="max-width:520px;margin:0 auto;background:#ffffff;border:1px solid #f0e4d7;border-radius:12px;padding:28px">
                <p style="font-weight:bold;color:#c2410c;font-size:18px;margin-top:0">InWiki</p>
                <p>{E(greeting)}</p>
                {paragraphs}
                <p style="margin:24px 0"><a href="{E(link)}" style="background:#c2410c;color:#ffffff;padding:12px 20px;border-radius:8px;text-decoration:none;font-weight:bold">{E(buttonText)}</a></p>
                <p style="color:#78716c;font-size:13px">Or copy this link into your browser:<br><span style="word-break:break-all">{E(link)}</span></p>
                <p style="color:#78716c;font-size:13px">{E(footer)}</p>
              </div>
            </body></html>
            """;
        return new EmailMessage(to, subject, text, html);
    }

    private static string Describe(TimeSpan span) =>
        span.TotalDays >= 1 ? $"{span.TotalDays:0} days" : span.TotalHours >= 1 ? $"{span.TotalHours:0} hour{(span.TotalHours >= 2 ? "s" : "")}" : $"{span.TotalMinutes:0} minutes";
}
