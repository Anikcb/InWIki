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
    DateTime CreatedAt)
{
    public static UserResponse From(User user) =>
        Create(user.Id, user.Name, user.Email, user.JobTitle, user.Role, user.CreatedAt);

    /// <summary>Used by queries to read only these columns, not the whole row.</summary>
    public static UserResponse Create(Guid id, string name, string email, string? jobTitle, UserRole role, DateTime createdAt) => new(
        id,
        name,
        email,
        jobTitle,
        role.ToString(),
        UserRoles.CanManageDocuments(role),
        UserRoles.CanManageUsers(role),
        // SQLite returns dates without a kind; mark them UTC so JSON ends with "Z".
        DateTime.SpecifyKind(createdAt, DateTimeKind.Utc));
}
