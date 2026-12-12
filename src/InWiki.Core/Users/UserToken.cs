namespace InWiki.Core.Users;

public enum UserTokenPurpose
{
    /// <summary>Sent when an admin invites someone: they choose their own password.</summary>
    Invitation,

    /// <summary>Sent from "Forgot password?".</summary>
    PasswordReset
}

/// <summary>
/// A one-time link sent by email. Only a SHA-256 hash of the secret in the link is stored, so a
/// copy of the database can't be used to take over accounts.
/// </summary>
public sealed class UserToken
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public Guid UserId { get; set; }
    public UserTokenPurpose Purpose { get; set; }
    public required string TokenHash { get; set; }
    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
    public DateTime ExpiresAt { get; set; }

    /// <summary>Set when the link is used. A used link never works again.</summary>
    public DateTime? UsedAt { get; set; }
}
