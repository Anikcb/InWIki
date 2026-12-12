using InWiki.Application.Messaging;
using InWiki.Core.Documents;
using InWiki.Core.Users;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;

namespace InWiki.Application.Users.Commands;

/// <summary>Creates the first account, as Admin. Needs the one-time setup code and only works while there are no users.</summary>
public sealed record SetUpFirstAdminCommand(string SetupCode, string Name, string? JobTitle, string Email, string Password)
    : ICommand<Result<SignedInUser>>;

internal sealed class SetUpFirstAdminValidator : IValidator<SetUpFirstAdminCommand>
{
    public Error? Validate(SetUpFirstAdminCommand command) =>
        (string.IsNullOrWhiteSpace(command.SetupCode) ? Error.Validation("Enter the setup code from the server log.") : null)
        ?? UserRules.Name(command.Name)
        ?? UserRules.JobTitle(command.JobTitle)
        ?? UserRules.Email(command.Email)
        ?? UserRules.Password(command.Password);
}

internal sealed class SetUpFirstAdminHandler(
    IDbContextFactory<InWikiDbContext> dbFactory,
    SetupCodeService setupCodes,
    IPasswordHasher<User> hasher) : ICommandHandler<SetUpFirstAdminCommand, Result<SignedInUser>>
{
    // Two setup requests at the same moment must not both create an admin.
    private static readonly SemaphoreSlim SetupLock = new(1, 1);

    public async Task<Result<SignedInUser>> HandleAsync(SetUpFirstAdminCommand command, CancellationToken ct)
    {
        await SetupLock.WaitAsync(ct);
        try
        {
            await using var db = await dbFactory.CreateDbContextAsync(ct);
            if (await db.Users.AnyAsync(ct)) return Error.Conflict("InWiki is already set up. Please sign in.");
            if (!setupCodes.IsValid(command.SetupCode))
                return Error.Unauthorized("That setup code is wrong. Check the server log for the code.");

            var user = UserRules.NewUser(command.Name, command.JobTitle, command.Email, UserRole.Admin, command.Password, hasher);
            db.Users.Add(user);
            await db.SaveChangesAsync(ct);

            setupCodes.Complete();
            return new SignedInUser(UserResponse.From(user), user.SecurityStamp);
        }
        finally
        {
            SetupLock.Release();
        }
    }
}
