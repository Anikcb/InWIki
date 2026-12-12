using InWiki.Application.Email;
using InWiki.Application.Messaging;
using InWiki.Core.Documents;
using InWiki.Core.Users;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;

namespace InWiki.Application.Users.Commands;

/// <summary>
/// "Forgot password?": emails a reset link if an account has this email. It always succeeds, so
/// nobody can use it to find out which emails have accounts.
/// </summary>
public sealed record RequestPasswordResetCommand(string Email) : ICommand<Result>;

internal sealed class RequestPasswordResetHandler(
    IDbContextFactory<InWikiDbContext> dbFactory,
    OneTimeLinks links,
    IEmailSender email,
    EmailQueue queue,
    ILogger<RequestPasswordResetHandler> logger) : ICommandHandler<RequestPasswordResetCommand, Result>
{
    // At most one reset email per account per minute, so the form can't be used to flood an inbox.
    private static readonly TimeSpan MinimumGap = TimeSpan.FromMinutes(1);

    public async Task<Result> HandleAsync(RequestPasswordResetCommand command, CancellationToken ct)
    {
        var address = User.NormalizeEmail(command.Email ?? "");
        await using var db = await dbFactory.CreateDbContextAsync(ct);
        var user = await db.Users.FirstOrDefaultAsync(u => u.Email == address, ct);
        if (user is null) return Result.Success();

        var since = DateTime.UtcNow - MinimumGap;
        if (await db.UserTokens.AnyAsync(t => t.UserId == user.Id && t.Purpose == UserTokenPurpose.PasswordReset && t.CreatedAt > since, ct))
            return Result.Success();

        var link = await links.CreateAsync(db, user.Id, UserTokenPurpose.PasswordReset, ct);
        if (email.IsConfigured)
        {
            queue.Enqueue(EmailTemplates.PasswordReset(user.Email, user.Name, link, OneTimeLinks.PasswordResetLifetime));
        }
        else
        {
            // Nothing can be sent. Only people who can read the server log see this; an admin can
            // also reset the password on the Users page.
            logger.LogWarning("Email isn't set up, so a password reset link for {Name} wasn't sent: {Link}", user.Name, link);
        }
        return Result.Success();
    }
}
