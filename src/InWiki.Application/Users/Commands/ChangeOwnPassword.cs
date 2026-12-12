using InWiki.Application.Messaging;
using InWiki.Core.Documents;
using InWiki.Core.Users;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;

namespace InWiki.Application.Users.Commands;

/// <summary>
/// A signed-in user changes their own password. They must know the current one. Their other sessions
/// are signed out; this one gets a new sign-in token.
/// </summary>
public sealed record ChangeOwnPasswordCommand(Guid UserId, string CurrentPassword, string NewPassword) : ICommand<Result<SignedInUser>>;

internal sealed class ChangeOwnPasswordValidator : IValidator<ChangeOwnPasswordCommand>
{
    public Error? Validate(ChangeOwnPasswordCommand command) => UserRules.Password(command.NewPassword);
}

internal sealed class ChangeOwnPasswordHandler(IDbContextFactory<InWikiDbContext> dbFactory, IPasswordHasher<User> hasher)
    : ICommandHandler<ChangeOwnPasswordCommand, Result<SignedInUser>>
{
    public async Task<Result<SignedInUser>> HandleAsync(ChangeOwnPasswordCommand command, CancellationToken ct)
    {
        await using var db = await dbFactory.CreateDbContextAsync(ct);
        var user = await db.Users.FirstOrDefaultAsync(u => u.Id == command.UserId, ct);
        if (user is null) return Error.NotFound("User not found.");

        // A validation error, not "unauthorized": the Angular app signs out on 401.
        if (hasher.VerifyHashedPassword(user, user.PasswordHash, command.CurrentPassword ?? "") == PasswordVerificationResult.Failed)
            return Error.Validation("Your current password is wrong.");

        UserRules.SetPassword(user, command.NewPassword, hasher);
        await db.SaveChangesAsync(ct);
        return new SignedInUser(UserResponse.From(user), user.SecurityStamp);
    }
}
