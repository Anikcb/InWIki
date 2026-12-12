using InWiki.Application.Messaging;
using InWiki.Core.Documents;
using InWiki.Core.Users;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;

namespace InWiki.Application.Users.Commands;

/// <summary>
/// Checks an email and password. It is a command, not a query, because it may upgrade the stored
/// password hash. The API turns the returned user into a sign-in token.
/// </summary>
public sealed record SignInCommand(string Email, string Password) : ICommand<Result<SignedInUser>>;

internal sealed class SignInHandler(IDbContextFactory<InWikiDbContext> dbFactory, IPasswordHasher<User> hasher)
    : ICommandHandler<SignInCommand, Result<SignedInUser>>
{
    private static readonly Error WrongCredentials = Error.Unauthorized("Wrong email or password.");

    // Checked when an email doesn't exist, so a wrong email takes as long as a wrong password.
    private static readonly string DummyHash = new PasswordHasher<User>().HashPassword(null!, "not-a-real-password");

    public async Task<Result<SignedInUser>> HandleAsync(SignInCommand command, CancellationToken ct)
    {
        var password = command.Password ?? "";
        var email = User.NormalizeEmail(command.Email ?? "");

        await using var db = await dbFactory.CreateDbContextAsync(ct);
        var user = await db.Users.FirstOrDefaultAsync(u => u.Email == email, ct);
        // An invited user who hasn't chosen a password yet can't sign in. The message stays the
        // same, so it doesn't tell anyone which emails have accounts.
        if (user is not { HasPassword: true })
        {
            hasher.VerifyHashedPassword(null!, DummyHash, password);
            return WrongCredentials;
        }

        var result = hasher.VerifyHashedPassword(user, user.PasswordHash, password);
        if (result == PasswordVerificationResult.Failed) return WrongCredentials;
        if (result == PasswordVerificationResult.SuccessRehashNeeded)
        {
            // Same password with a stronger hash: the security stamp stays, so no one is signed out.
            user.PasswordHash = hasher.HashPassword(user, password);
            await db.SaveChangesAsync(ct);
        }
        return new SignedInUser(UserResponse.From(user), user.SecurityStamp);
    }
}
