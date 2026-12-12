using InWiki.Application.Messaging;
using InWiki.Application.Users.Queries;
using InWiki.Core.Documents;
using InWiki.Core.Users;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;

namespace InWiki.Application.Users.Commands;

/// <summary>
/// Chooses a password from an invitation or reset link, and signs in. The link is used up, the
/// account's other links stop working, and its other sessions are signed out.
/// </summary>
public sealed record SetPasswordWithLinkCommand(string Token, string Password) : ICommand<Result<SignedInUser>>;

internal sealed class SetPasswordWithLinkValidator : IValidator<SetPasswordWithLinkCommand>
{
    public Error? Validate(SetPasswordWithLinkCommand command) => UserRules.Password(command.Password);
}

internal sealed class SetPasswordWithLinkHandler(IDbContextFactory<InWikiDbContext> dbFactory, IPasswordHasher<User> hasher)
    : ICommandHandler<SetPasswordWithLinkCommand, Result<SignedInUser>>
{
    public async Task<Result<SignedInUser>> HandleAsync(SetPasswordWithLinkCommand command, CancellationToken ct)
    {
        await using var db = await dbFactory.CreateDbContextAsync(ct);
        var token = await OneTimeLinks.FindValidAsync(db, command.Token, ct);
        var user = token is null ? null : await db.Users.FirstOrDefaultAsync(u => u.Id == token.UserId, ct);
        if (token is null || user is null) return Error.NotFound(CheckPasswordLinkHandler.InvalidLink);

        token.UsedAt = DateTime.UtcNow;
        UserRules.SetPassword(user, command.Password, hasher);

        // Only one save can mark the link as used: if two requests race, the second finds it used.
        var claimed = await db.UserTokens
            .Where(t => t.Id == token.Id && t.UsedAt == null)
            .ExecuteUpdateAsync(s => s.SetProperty(t => t.UsedAt, token.UsedAt), ct);
        if (claimed == 0) return Error.NotFound(CheckPasswordLinkHandler.InvalidLink);

        await db.SaveChangesAsync(ct);
        await db.UserTokens.Where(t => t.UserId == user.Id && t.UsedAt == null).ExecuteDeleteAsync(ct);
        return new SignedInUser(UserResponse.From(user), user.SecurityStamp);
    }
}
