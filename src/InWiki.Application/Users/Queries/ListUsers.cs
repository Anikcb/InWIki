using InWiki.Application.Messaging;
using InWiki.Core.Documents;
using Microsoft.EntityFrameworkCore;

namespace InWiki.Application.Users.Queries;

/// <summary>Everyone's account, sorted by name, for the Users page.</summary>
public sealed record ListUsersQuery : IQuery<IReadOnlyList<UserResponse>>;

internal sealed class ListUsersHandler(IDbContextFactory<InWikiDbContext> dbFactory)
    : IQueryHandler<ListUsersQuery, IReadOnlyList<UserResponse>>
{
    public async Task<IReadOnlyList<UserResponse>> HandleAsync(ListUsersQuery query, CancellationToken ct)
    {
        await using var db = await dbFactory.CreateDbContextAsync(ct);
        // Read only the columns the page shows, never the password hash.
        return await db.Users
            .OrderBy(u => u.Name)
            .Select(u => UserResponse.Create(u.Id, u.Name, u.Email, u.JobTitle, u.Role, u.PasswordHash != "", u.CreatedAt))
            .ToListAsync(ct);
    }
}
