using InWiki.Application.Messaging;
using InWiki.Core.Documents;
using InWiki.Core.Users;
using Microsoft.EntityFrameworkCore;

namespace InWiki.Application.Users.Queries;

/// <summary>Who a link is for, so the page can greet them before they choose a password.</summary>
public sealed record PasswordLinkResponse(string Purpose, string Name, string Email);

/// <summary>Checks an invitation or reset link without using it up.</summary>
public sealed record CheckPasswordLinkQuery(string Token) : IQuery<Result<PasswordLinkResponse>>;

internal sealed class CheckPasswordLinkHandler(IDbContextFactory<InWikiDbContext> dbFactory)
    : IQueryHandler<CheckPasswordLinkQuery, Result<PasswordLinkResponse>>
{
    public const string InvalidLink = "This link doesn’t work any more. Links work once and expire. Ask for a new one.";

    public async Task<Result<PasswordLinkResponse>> HandleAsync(CheckPasswordLinkQuery query, CancellationToken ct)
    {
        await using var db = await dbFactory.CreateDbContextAsync(ct);
        var token = await OneTimeLinks.FindValidAsync(db, query.Token, ct);
        var user = token is null ? null : await db.Users.AsNoTracking().FirstOrDefaultAsync(u => u.Id == token.UserId, ct);
        return user is null
            ? Error.NotFound(InvalidLink)
            : new PasswordLinkResponse(token!.Purpose == UserTokenPurpose.Invitation ? "invitation" : "reset", user.Name, user.Email);
    }
}
