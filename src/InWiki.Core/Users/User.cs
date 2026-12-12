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

    public string PasswordHash { get; set; } = "";
    public UserRole Role { get; set; } = UserRole.Member;
    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;

    public static string NormalizeEmail(string email) => email.Trim().ToLowerInvariant();
}
