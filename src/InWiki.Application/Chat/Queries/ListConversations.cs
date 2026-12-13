using InWiki.Application.Messaging;
using InWiki.Core.Documents;
using Microsoft.EntityFrameworkCore;

namespace InWiki.Application.Chat.Queries;

/// <summary>The user's own chats, the most recently used first.</summary>
public sealed record ListConversationsQuery(Guid UserId) : IQuery<IReadOnlyList<ConversationSummary>>;

internal sealed class ListConversationsHandler(IDbContextFactory<InWikiDbContext> dbFactory)
    : IQueryHandler<ListConversationsQuery, IReadOnlyList<ConversationSummary>>
{
    public const int Limit = 200;

    public async Task<IReadOnlyList<ConversationSummary>> HandleAsync(ListConversationsQuery query, CancellationToken ct)
    {
        await using var db = await dbFactory.CreateDbContextAsync(ct);
        var rows = await db.Conversations
            .Where(c => c.UserId == query.UserId)
            .OrderByDescending(c => c.UpdatedAt)
            .Take(Limit)
            .Select(c => new { c.Id, c.Title, c.UpdatedAt })
            .ToListAsync(ct);
        return rows.Select(c => new ConversationSummary(c.Id, c.Title, DateTime.SpecifyKind(c.UpdatedAt, DateTimeKind.Utc))).ToList();
    }
}
