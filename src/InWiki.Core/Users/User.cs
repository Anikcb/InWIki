namespace InWiki.Core.Users;

/// <summary>
/// What a person may do in InWiki. This is separate from their job title: a CEO can be a Member,
/// and the IT person who runs InWiki can be an Admin.
/// </summary>
public enum UserRole
{
    /// <summary>Asks questions only.</summary>
    Member,

    /// <summary>Also uploads and manages documents.</summary>
    Editor,

    /// <summary>Also manages user accounts and roles.</summary>
    Admin
}

public static class UserRoles
{
    public static bool CanManageDocuments(UserRole role) => role is UserRole.Editor or UserRole.Admin;

    public static bool CanManageUsers(UserRole role) => role is UserRole.Admin;
}

/// <summary>Someone who can sign in to InWiki.</summary>
public sealed class User
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public required string Name { get; set; }

    /// <summary>Stored trimmed and in lower case, so sign-in ignores letter case.</summary>
    public required string Email { get; set; }

    /// <summary>Optional, for display only, like "CEO" or "HR Manager". It gives no permissions.</summary>
    public string? JobTitle { get; set; }

    /// <summary>Empty until an invited user sets their password from the invitation email.</summary>
    public string PasswordHash { get; set; } = "";

    /// <summary>
    /// Changes whenever the password changes. Sign-in tokens carry it, so a password change or
    /// reset signs out every other session of this account.
    /// </summary>
    public string SecurityStamp { get; set; } = NewSecurityStamp();
    public UserRole Role { get; set; } = UserRole.Member;
    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;

    /// <summary>False for an invited user who hasn't set a password yet.</summary>
    public bool HasPassword => PasswordHash.Length > 0;

    public static string NormalizeEmail(string email) => email.Trim().ToLowerInvariant();

    public static string NewSecurityStamp() => Guid.NewGuid().ToString("N");
}
