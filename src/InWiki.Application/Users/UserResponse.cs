using InWiki.Core.Users;

namespace InWiki.Application.Users;

/// <summary>A user as the API shows it. The password hash never leaves the application layer.</summary>
public sealed record UserResponse(
    Guid Id,
    string Name,
    string Email,
    string? JobTitle,
    string Role,
    bool CanManageDocuments,
    bool CanManageUsers,
    bool PasswordSet,
    DateTime CreatedAt)
{
    public static UserResponse From(User user) =>
        Create(user.Id, user.Name, user.Email, user.JobTitle, user.Role, user.HasPassword, user.CreatedAt);

    /// <summary>Used by queries to read only these columns, not the whole row.</summary>
    public static UserResponse Create(Guid id, string name, string email, string? jobTitle, UserRole role, bool passwordSet, DateTime createdAt) => new(
        id,
        name,
        email,
        jobTitle,
        role.ToString(),
        UserRoles.CanManageDocuments(role),
        UserRoles.CanManageUsers(role),
        // False while an invited user hasn't chosen a password yet.
        passwordSet,
        // SQLite returns dates without a kind; mark them UTC so JSON ends with "Z".
        DateTime.SpecifyKind(createdAt, DateTimeKind.Utc));
}
