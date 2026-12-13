using InWiki.Application.Messaging;
using InWiki.Core.Documents;
using Microsoft.EntityFrameworkCore;

namespace InWiki.Application.Documents.Queries;

/// <summary>Everyone with an account, by name, to choose who a personal document is for.</summary>
public sealed record ListPeopleQuery : IQuery<IReadOnlyList<PersonResponse>>;

internal sealed class ListPeopleHandler(IDbContextFactory<InWikiDbContext> dbFactory)
    : IQueryHandler<ListPeopleQuery, IReadOnlyList<PersonResponse>>
{
    public async Task<IReadOnlyList<PersonResponse>> HandleAsync(ListPeopleQuery query, CancellationToken ct)
    {
        await using var db = await dbFactory.CreateDbContextAsync(ct);
        return await db.Users
            .OrderBy(u => u.Name)
            .Select(u => new PersonResponse(u.Id, u.Name, u.Email, u.JobTitle))
            .ToListAsync(ct);
    }
}
