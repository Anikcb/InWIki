using InWiki.Application.Messaging;
using InWiki.Core.Documents;
using InWiki.Core.Users;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;

namespace InWiki.Application.Users.Commands;

/// <summary>A signed-in user changes their own password. They must know the current one.</summary>
public sealed record ChangeOwnPasswordCommand(Guid UserId, string CurrentPassword, string NewPassword) : ICommand<Result>;

internal sealed class ChangeOwnPasswordValidator : IValidator<ChangeOwnPasswordCommand>
{
    public Error? Validate(ChangeOwnPasswordCommand command) => UserRules.Password(command.NewPassword);
}

internal sealed class ChangeOwnPasswordHandler(IDbContextFactory<InWikiDbContext> dbFactory, IPasswordHasher<User> hasher)
    : ICommandHandler<ChangeOwnPasswordCommand, Result>
{
    public async Task<Result> HandleAsync(ChangeOwnPasswordCommand command, CancellationToken ct)
    {
        await using var db = await dbFactory.CreateDbContextAsync(ct);
        var user = await db.Users.FirstOrDefaultAsync(u => u.Id == command.UserId, ct);
        if (user is null) return Error.NotFound("User not found.");

        // A validation error, not "unauthorized": the Angular app signs out on 401.
        if (hasher.VerifyHashedPassword(user, user.PasswordHash, command.CurrentPassword ?? "") == PasswordVerificationResult.Failed)
            return Error.Validation("Your current password is wrong.");

        user.PasswordHash = hasher.HashPassword(user, command.NewPassword);
        await db.SaveChangesAsync(ct);
        return Result.Success();
    }
}
