using InWiki.Application.Messaging;
using InWiki.Core.Documents;
using Microsoft.EntityFrameworkCore;

namespace InWiki.Application.Chat.Queries;

/// <summary>One of the user's chats with all its messages, to show it again.</summary>
public sealed record GetConversationQuery(Guid UserId, Guid ConversationId) : IQuery<Result<ConversationResponse>>;

internal sealed class GetConversationHandler(IDbContextFactory<InWikiDbContext> dbFactory)
    : IQueryHandler<GetConversationQuery, Result<ConversationResponse>>
{
    public async Task<Result<ConversationResponse>> HandleAsync(GetConversationQuery query, CancellationToken ct)
    {
        await using var db = await dbFactory.CreateDbContextAsync(ct);
        var conversation = await db.Conversations
            .AsNoTracking()
            .Include(c => c.Messages.OrderBy(m => m.Id))
            .FirstOrDefaultAsync(c => c.Id == query.ConversationId && c.UserId == query.UserId, ct);
        if (conversation is null) return Error.NotFound("Chat not found.");

        return new ConversationResponse(
            conversation.Id,
            conversation.Title,
            DateTime.SpecifyKind(conversation.UpdatedAt, DateTimeKind.Utc),
            conversation.Messages.Select(ConversationMessageResponse.From).ToList());
    }
}
