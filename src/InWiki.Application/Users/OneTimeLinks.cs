using System.Security.Cryptography;
using System.Text;
using InWiki.Core;
using InWiki.Core.Documents;
using InWiki.Core.Users;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;

namespace InWiki.Application.Users;

/// <summary>
/// One-time links for invitations and password resets. The link carries a random secret; the
/// database keeps only its SHA-256 hash. The secret is in the URL fragment (after #), which browsers
/// never send to the server, so it doesn't end up in server or proxy logs.
/// </summary>
public sealed class OneTimeLinks
{
    public static readonly TimeSpan InvitationLifetime = TimeSpan.FromDays(7);
    public static readonly TimeSpan PasswordResetLifetime = TimeSpan.FromHours(1);

    private readonly string publicUrl;

    public OneTimeLinks(IOptions<InWikiOptions> options)
    {
        var url = options.Value.PublicUrl.Trim().TrimEnd('/');
        if (!Uri.TryCreate(url, UriKind.Absolute, out var uri) || (uri.Scheme != "http" && uri.Scheme != "https"))
            throw new InvalidOperationException("InWiki:PublicUrl must be the full address of InWiki, like https://wiki.example.com.");
        publicUrl = url;
    }

    /// <summary>
    /// Saves a new link for the user and returns its address. Older unused links of the same
    /// kind stop working, so only the newest email counts.
    /// </summary>
    public async Task<string> CreateAsync(InWikiDbContext db, Guid userId, UserTokenPurpose purpose, CancellationToken ct)
    {
        await db.UserTokens.Where(t => t.UserId == userId && t.Purpose == purpose && t.UsedAt == null).ExecuteDeleteAsync(ct);

        var secret = Convert.ToBase64String(RandomNumberGenerator.GetBytes(32)).TrimEnd('=').Replace('+', '-').Replace('/', '_');
        db.UserTokens.Add(new UserToken
        {
            UserId = userId,
            Purpose = purpose,
            TokenHash = Hash(secret),
            ExpiresAt = DateTime.UtcNow + (purpose == UserTokenPurpose.Invitation ? InvitationLifetime : PasswordResetLifetime),
        });
        await db.SaveChangesAsync(ct);
        return $"{publicUrl}/set-password#token={secret}";
    }

    /// <summary>The unused, unexpired link with this secret, or null.</summary>
    public static Task<UserToken?> FindValidAsync(InWikiDbContext db, string? secret, CancellationToken ct)
    {
        if (string.IsNullOrWhiteSpace(secret) || secret.Length > 100) return Task.FromResult<UserToken?>(null);
        var hash = Hash(secret.Trim());
        var now = DateTime.UtcNow;
        return db.UserTokens.FirstOrDefaultAsync(t => t.TokenHash == hash && t.UsedAt == null && t.ExpiresAt > now, ct);
    }

    internal static string Hash(string secret) => Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(secret)));
}
