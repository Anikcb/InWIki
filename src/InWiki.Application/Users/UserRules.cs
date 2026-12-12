using InWiki.Application.Messaging;
using InWiki.Core.Users;
using Microsoft.AspNetCore.Identity;

namespace InWiki.Application.Users;

/// <summary>The rules for user input, shared by the validators of the user commands.</summary>
internal static class UserRules
{
    public const int MinPasswordLength = 8;
    public const int MaxNameLength = 100;

    public static Error? Name(string? name) =>
        (name?.Trim().Length ?? 0) is 0 or > MaxNameLength ? Error.Validation("Enter a name of up to 100 characters.") : null;

    public static Error? JobTitle(string? jobTitle) =>
        CleanJobTitle(jobTitle) is { Length: > MaxNameLength } ? Error.Validation("Enter a job title of up to 100 characters.") : null;

    public static Error? Email(string? email)
    {
        var value = User.NormalizeEmail(email ?? "");
        var at = value.IndexOf('@');
        var valid = value.Length <= 256 && at > 0 && at == value.LastIndexOf('@') && at < value.Length - 1 && !value.Contains(' ');
        return valid ? null : Error.Validation("Enter a valid email address.");
    }

    public static Error? Password(string? password) =>
        password is null || password.Length < MinPasswordLength
            ? Error.Validation($"Use a password of at least {MinPasswordLength} characters.")
            : password.Length > 200 ? Error.Validation("That password is too long.") : null;

    public static string? CleanJobTitle(string? jobTitle) =>
        string.IsNullOrWhiteSpace(jobTitle) ? null : jobTitle.Trim();

    /// <summary>A new user from validated input, with the password hashed.</summary>
    public static User NewUser(string name, string? jobTitle, string email, UserRole role, string password, IPasswordHasher<User> hasher)
    {
        var user = new User { Name = name.Trim(), JobTitle = CleanJobTitle(jobTitle), Email = User.NormalizeEmail(email), Role = role };
        user.PasswordHash = hasher.HashPassword(user, password);
        return user;
    }
}
