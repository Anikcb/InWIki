using InWiki.Application.Messaging;
using InWiki.Core.Documents;
using InWiki.Core.Users;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;

namespace InWiki.Application.Users.Commands;

/// <summary>
/// An admin sets a new password for someone, for example when email isn't set up. It signs them out
/// everywhere and cancels their open invitation and reset links.
/// </summary>
public sealed record ResetPasswordCommand(Guid UserId, string NewPassword) : ICommand<Result>;

internal sealed class ResetPasswordValidator : IValidator<ResetPasswordCommand>
{
    public Error? Validate(ResetPasswordCommand command) => UserRules.Password(command.NewPassword);
}

internal sealed class ResetPasswordHandler(IDbContextFactory<InWikiDbContext> dbFactory, IPasswordHasher<User> hasher)
    : ICommandHandler<ResetPasswordCommand, Result>
{
    public async Task<Result> HandleAsync(ResetPasswordCommand command, CancellationToken ct)
    {
        await using var db = await dbFactory.CreateDbContextAsync(ct);
        var user = await db.Users.FirstOrDefaultAsync(u => u.Id == command.UserId, ct);
        if (user is null) return Error.NotFound("User not found.");

        UserRules.SetPassword(user, command.NewPassword, hasher);
        await db.SaveChangesAsync(ct);
        await db.UserTokens.Where(t => t.UserId == user.Id && t.UsedAt == null).ExecuteDeleteAsync(ct);
        return Result.Success();
    }
}
