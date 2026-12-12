using InWiki.Application.Messaging;
using InWiki.Core.Documents;
using InWiki.Core.Users;
using Microsoft.EntityFrameworkCore;

namespace InWiki.Application.Users.Commands;

/// <summary>
/// An admin changes someone's role and job title. Admins can't change their own role, so there is
/// always at least one admin (only admins can manage users).
/// </summary>
public sealed record UpdateUserCommand(Guid UserId, UserRole Role, string? JobTitle, Guid ActingUserId)
    : ICommand<Result<UserResponse>>;

internal sealed class UpdateUserValidator : IValidator<UpdateUserCommand>
{
    public Error? Validate(UpdateUserCommand command) => UserRules.JobTitle(command.JobTitle);
}

internal sealed class UpdateUserHandler(IDbContextFactory<InWikiDbContext> dbFactory)
    : ICommandHandler<UpdateUserCommand, Result<UserResponse>>
{
    public async Task<Result<UserResponse>> HandleAsync(UpdateUserCommand command, CancellationToken ct)
    {
        await using var db = await dbFactory.CreateDbContextAsync(ct);
        var user = await db.Users.FirstOrDefaultAsync(u => u.Id == command.UserId, ct);
        if (user is null) return Error.NotFound("User not found.");
        if (user.Id == command.ActingUserId && user.Role != command.Role)
            return Error.Validation("You can't change your own role.");

        user.Role = command.Role;
        user.JobTitle = UserRules.CleanJobTitle(command.JobTitle);
        await db.SaveChangesAsync(ct);
        return UserResponse.From(user);
    }
}
