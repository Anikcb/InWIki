using InWiki.Application.Messaging;
using InWiki.Core.Documents;
using InWiki.Core.Users;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;

namespace InWiki.Application.Users.Commands;

/// <summary>An admin adds a person with a role, an optional job title and a first password.</summary>
public sealed record CreateUserCommand(string Name, string? JobTitle, string Email, UserRole Role, string Password)
    : ICommand<Result<UserResponse>>;

internal sealed class CreateUserValidator : IValidator<CreateUserCommand>
{
    public Error? Validate(CreateUserCommand command) =>
        UserRules.Name(command.Name)
        ?? UserRules.JobTitle(command.JobTitle)
        ?? UserRules.Email(command.Email)
        ?? UserRules.Password(command.Password);
}

internal sealed class CreateUserHandler(IDbContextFactory<InWikiDbContext> dbFactory, IPasswordHasher<User> hasher)
    : ICommandHandler<CreateUserCommand, Result<UserResponse>>
{
    public async Task<Result<UserResponse>> HandleAsync(CreateUserCommand command, CancellationToken ct)
    {
        var user = UserRules.NewUser(command.Name, command.JobTitle, command.Email, command.Role, command.Password, hasher);

        await using var db = await dbFactory.CreateDbContextAsync(ct);
        if (await db.Users.AnyAsync(u => u.Email == user.Email, ct))
            return Error.Conflict("A user with this email already exists.");

        db.Users.Add(user);
        await db.SaveChangesAsync(ct);
        return UserResponse.From(user);
    }
}
