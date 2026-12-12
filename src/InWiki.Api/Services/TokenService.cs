using System.Security.Cryptography;
using System.Text;
using InWiki.Application.Users;
using InWiki.Core;
using Microsoft.IdentityModel.JsonWebTokens;
using Microsoft.IdentityModel.Tokens;

namespace InWiki.Api.Services;

/// <summary>Issues the signed tokens (JWT) the Angular app sends with every request.</summary>
public sealed class TokenService(SymmetricSecurityKey key, InWikiOptions options)
{
    public const string Issuer = "InWiki";
    public const string Audience = "InWiki";

    // Short claim names, read back with MapInboundClaims = false.
    public const string IdClaim = "sub";
    public const string NameClaim = "name";
    public const string RoleClaim = "role";
    public const string StampClaim = "stamp";

    private readonly JsonWebTokenHandler handler = new();

    public SymmetricSecurityKey Key => key;

    public (string Token, DateTime ExpiresAt) CreateToken(SignedInUser signedIn)
    {
        var user = signedIn.User;
        var expiresAt = DateTime.UtcNow.AddHours(options.TokenLifetimeHours);
        var token = handler.CreateToken(new SecurityTokenDescriptor
        {
            Issuer = Issuer,
            Audience = Audience,
            Expires = expiresAt,
            SigningCredentials = new SigningCredentials(key, SecurityAlgorithms.HmacSha256),
            Claims = new Dictionary<string, object>
            {
                [IdClaim] = user.Id.ToString(),
                [NameClaim] = user.Name,
                ["email"] = user.Email,
                [RoleClaim] = user.Role,
                // Changes with the password, so a new password signs out older tokens.
                [StampClaim] = signedIn.SecurityStamp,
            },
        });
        return (token, expiresAt);
    }

    /// <summary>
    /// Uses InWiki:JwtKey if set. Otherwise creates a random key once and keeps it in the data
    /// folder, so sign-ins survive restarts without anyone having to invent a secret.
    /// </summary>
    public static SymmetricSecurityKey LoadKey(InWikiOptions options, string dataPath)
    {
        if (!string.IsNullOrWhiteSpace(options.JwtKey))
        {
            if (options.JwtKey.Length < 32)
                throw new InvalidOperationException("InWiki:JwtKey must be at least 32 characters.");
            return new SymmetricSecurityKey(Encoding.UTF8.GetBytes(options.JwtKey));
        }

        var path = Path.Combine(dataPath, "jwt.key");
        if (!File.Exists(path))
        {
            File.WriteAllText(path, Convert.ToBase64String(RandomNumberGenerator.GetBytes(64)));
        }
        return new SymmetricSecurityKey(Convert.FromBase64String(File.ReadAllText(path).Trim()));
    }
}
