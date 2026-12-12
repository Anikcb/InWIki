using InWiki.Application.Messaging;
using InWiki.Core.Documents;
using Microsoft.EntityFrameworkCore;

namespace InWiki.Application.Users.Queries;

public sealed record SessionInfo(string Role, string SecurityStamp);

/// <summary>
/// Checked on every request with a sign-in token: the account must still exist with the same role
/// and security stamp. So a removed user, a changed role or a new password takes effect at once.
/// </summary>
public sealed record GetSessionQuery(Guid UserId) : IQuery<SessionInfo?>;

internal sealed class GetSessionHandler(IDbContextFactory<InWikiDbContext> dbFactory) : IQueryHandler<GetSessionQuery, SessionInfo?>
{
    public async Task<SessionInfo?> HandleAsync(GetSessionQuery query, CancellationToken ct)
    {
        await using var db = await dbFactory.CreateDbContextAsync(ct);
        var user = await db.Users
            .Where(u => u.Id == query.UserId)
            .Select(u => new { u.Role, u.SecurityStamp })
            .FirstOrDefaultAsync(ct);
        return user is null ? null : new SessionInfo(user.Role.ToString(), user.SecurityStamp);
    }
}
