using InWiki.Core.Documents;
using InWiki.Core.Users;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;

namespace InWiki.Api.Services;

/// <summary>The result of changing users: the user, or a message to show.</summary>
public sealed record UserResult(User? User, string? Error)
{
    public static UserResult Fail(string error) => new(null, error);
}

/// <summary>User accounts: sign-in, first-time setup and account management.</summary>
public sealed class UserService(IDbContextFactory<InWikiDbContext> dbFactory)
{
    public const int MinPasswordLength = 8;

    private readonly PasswordHasher<User> hasher = new();
    private readonly SemaphoreSlim setupLock = new(1, 1);

    // Checked when an email doesn't exist, so a wrong email takes as long as a wrong password.
    private static readonly string DummyHash = new PasswordHasher<User>().HashPassword(null!, "not-a-real-password");

    public async Task<bool> AnyUsersAsync(CancellationToken ct)
    {
        await using var db = await dbFactory.CreateDbContextAsync(ct);
        return await db.Users.AnyAsync(ct);
    }

    public async Task<User?> FindAsync(Guid id, CancellationToken ct)
    {
        await using var db = await dbFactory.CreateDbContextAsync(ct);
        return await db.Users.AsNoTracking().FirstOrDefaultAsync(u => u.Id == id, ct);
    }

    public async Task<List<User>> ListAsync(CancellationToken ct)
    {
        await using var db = await dbFactory.CreateDbContextAsync(ct);
        return await db.Users.AsNoTracking().OrderBy(u => u.Name).ToListAsync(ct);
    }

    /// <summary>Returns the user if the email and password match, otherwise null.</summary>
    public async Task<User?> SignInAsync(string email, string password, CancellationToken ct)
    {
        await using var db = await dbFactory.CreateDbContextAsync(ct);
        var normalized = User.NormalizeEmail(email);
        var user = await db.Users.FirstOrDefaultAsync(u => u.Email == normalized, ct);
        if (user is null)
        {
            hasher.VerifyHashedPassword(null!, DummyHash, password);
            return null;
        }

        var result = hasher.VerifyHashedPassword(user, user.PasswordHash, password);
        if (result == PasswordVerificationResult.Failed) return null;
        if (result == PasswordVerificationResult.SuccessRehashNeeded)
        {
            user.PasswordHash = hasher.HashPassword(user, password);
            await db.SaveChangesAsync(ct);
        }
        return user;
    }

    /// <summary>Creates the first account (as CEO). Only works while there are no users at all.</summary>
    public async Task<UserResult> SetUpFirstOwnerAsync(string name, string email, string password, CancellationToken ct)
    {
        await setupLock.WaitAsync(ct);
        try
        {
            if (await AnyUsersAsync(ct)) return UserResult.Fail("InWiki is already set up. Please sign in.");
            return await CreateAsync(name, email, UserRole.Ceo, password, ct);
        }
        finally
        {
            setupLock.Release();
        }
    }

    public async Task<UserResult> CreateAsync(string name, string email, UserRole role, string password, CancellationToken ct)
    {
        name = name?.Trim() ?? "";
        email = User.NormalizeEmail(email ?? "");
        if (name.Length is 0 or > 100) return UserResult.Fail("Enter a name of up to 100 characters.");
        if (!IsValidEmail(email)) return UserResult.Fail("Enter a valid email address.");
        if (PasswordProblem(password) is { } problem) return UserResult.Fail(problem);

        await using var db = await dbFactory.CreateDbContextAsync(ct);
        if (await db.Users.AnyAsync(u => u.Email == email, ct))
            return UserResult.Fail("A user with this email already exists.");

        var user = new User { Name = name, Email = email, Role = role };
        user.PasswordHash = hasher.HashPassword(user, password);
        db.Users.Add(user);
        await db.SaveChangesAsync(ct);
        return new UserResult(user, null);
    }

    /// <summary>Changes another user's role. Nobody can change their own role, so an owner always remains.</summary>
    public async Task<UserResult> ChangeRoleAsync(Guid id, UserRole role, Guid actingUserId, CancellationToken ct)
    {
        if (id == actingUserId) return UserResult.Fail("You can't change your own role.");

        await using var db = await dbFactory.CreateDbContextAsync(ct);
        var user = await db.Users.FirstOrDefaultAsync(u => u.Id == id, ct);
        if (user is null) return UserResult.Fail("User not found.");

        user.Role = role;
        await db.SaveChangesAsync(ct);
        return new UserResult(user, null);
    }

    /// <summary>Sets a new password for another user, for example when they forgot theirs.</summary>
    public async Task<UserResult> ResetPasswordAsync(Guid id, string newPassword, CancellationToken ct)
    {
        if (PasswordProblem(newPassword) is { } problem) return UserResult.Fail(problem);

        await using var db = await dbFactory.CreateDbContextAsync(ct);
        var user = await db.Users.FirstOrDefaultAsync(u => u.Id == id, ct);
        if (user is null) return UserResult.Fail("User not found.");

        user.PasswordHash = hasher.HashPassword(user, newPassword);
        await db.SaveChangesAsync(ct);
        return new UserResult(user, null);
    }

    public async Task<UserResult> ChangeOwnPasswordAsync(Guid id, string currentPassword, string newPassword, CancellationToken ct)
    {
        if (PasswordProblem(newPassword) is { } problem) return UserResult.Fail(problem);

        await using var db = await dbFactory.CreateDbContextAsync(ct);
        var user = await db.Users.FirstOrDefaultAsync(u => u.Id == id, ct);
        if (user is null) return UserResult.Fail("User not found.");
        if (hasher.VerifyHashedPassword(user, user.PasswordHash, currentPassword) == PasswordVerificationResult.Failed)
            return UserResult.Fail("Your current password is wrong.");

        user.PasswordHash = hasher.HashPassword(user, newPassword);
        await db.SaveChangesAsync(ct);
        return new UserResult(user, null);
    }

    /// <summary>Deletes another user. Nobody can delete themselves, so an owner always remains.</summary>
    public async Task<string?> DeleteAsync(Guid id, Guid actingUserId, CancellationToken ct)
    {
        if (id == actingUserId) return "You can't delete your own account.";

        await using var db = await dbFactory.CreateDbContextAsync(ct);
        var deleted = await db.Users.Where(u => u.Id == id).ExecuteDeleteAsync(ct);
        return deleted == 0 ? "User not found." : null;
    }

    private static string? PasswordProblem(string? password) =>
        password is null || password.Length < MinPasswordLength
            ? $"Use a password of at least {MinPasswordLength} characters."
            : password.Length > 200 ? "That password is too long." : null;

    private static bool IsValidEmail(string email)
    {
        var at = email.IndexOf('@');
        return email.Length <= 256 && at > 0 && at == email.LastIndexOf('@') && at < email.Length - 1 && !email.Contains(' ');
    }
}
