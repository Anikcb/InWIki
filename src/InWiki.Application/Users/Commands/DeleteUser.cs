using InWiki.Application.Messaging;
using InWiki.Core.Documents;
using Microsoft.EntityFrameworkCore;

namespace InWiki.Application.Users.Commands;

/// <summary>An admin removes someone. Admins can't remove themselves, so an admin always remains.</summary>
public sealed record DeleteUserCommand(Guid UserId, Guid ActingUserId) : ICommand<Result>;

internal sealed class DeleteUserValidator : IValidator<DeleteUserCommand>
{
    public Error? Validate(DeleteUserCommand command) =>
        command.UserId == command.ActingUserId ? Error.Validation("You can't delete your own account.") : null;
}

internal sealed class DeleteUserHandler(IDbContextFactory<InWikiDbContext> dbFactory) : ICommandHandler<DeleteUserCommand, Result>
{
    public async Task<Result> HandleAsync(DeleteUserCommand command, CancellationToken ct)
    {
        await using var db = await dbFactory.CreateDbContextAsync(ct);
        var deleted = await db.Users.Where(u => u.Id == command.UserId).ExecuteDeleteAsync(ct);
        return deleted == 0 ? Error.NotFound("User not found.") : Result.Success();
    }
}
