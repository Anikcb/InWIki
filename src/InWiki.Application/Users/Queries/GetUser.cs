using InWiki.Application.Messaging;
using InWiki.Core.Documents;
using Microsoft.EntityFrameworkCore;

namespace InWiki.Application.Users.Queries;

/// <summary>One user by id: the signed-in user's own account, and the check that a token's account still exists.</summary>
public sealed record GetUserQuery(Guid UserId) : IQuery<Result<UserResponse>>;

internal sealed class GetUserHandler(IDbContextFactory<InWikiDbContext> dbFactory) : IQueryHandler<GetUserQuery, Result<UserResponse>>
{
    public async Task<Result<UserResponse>> HandleAsync(GetUserQuery query, CancellationToken ct)
    {
        await using var db = await dbFactory.CreateDbContextAsync(ct);
        var user = await db.Users
            .Where(u => u.Id == query.UserId)
            .Select(u => UserResponse.Create(u.Id, u.Name, u.Email, u.JobTitle, u.Role, u.PasswordHash != "", u.CreatedAt))
            .FirstOrDefaultAsync(ct);
        return user is null ? Error.NotFound("User not found.") : user;
    }
}
