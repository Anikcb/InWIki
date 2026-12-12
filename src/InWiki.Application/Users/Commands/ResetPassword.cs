using InWiki.Application.Messaging;
using InWiki.Core.Documents;
using InWiki.Core.Users;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;

namespace InWiki.Application.Users.Commands;

/// <summary>An admin sets a new password for someone, for example when they forgot theirs.</summary>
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

        user.PasswordHash = hasher.HashPassword(user, command.NewPassword);
        await db.SaveChangesAsync(ct);
        return Result.Success();
    }
}
