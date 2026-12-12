namespace InWiki.Core.Users;

/// <summary>What a person can do. CEO, CTO and HR own the knowledge base; employees only ask.</summary>
public enum UserRole
{
    Ceo,
    Cto,
    Hr,
    Employee
}

public static class UserRoles
{
    /// <summary>Roles that may upload and manage documents and user accounts.</summary>
    public static readonly UserRole[] Owners = [UserRole.Ceo, UserRole.Cto, UserRole.Hr];

    public static bool IsOwner(UserRole role) => Owners.Contains(role);
}

/// <summary>Someone who can sign in to InWiki.</summary>
public sealed class User
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public required string Name { get; set; }

    /// <summary>Stored trimmed and in lower case, so sign-in ignores letter case.</summary>
    public required string Email { get; set; }

    public string PasswordHash { get; set; } = "";
    public UserRole Role { get; set; } = UserRole.Employee;
    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;

    public static string NormalizeEmail(string email) => email.Trim().ToLowerInvariant();
}
