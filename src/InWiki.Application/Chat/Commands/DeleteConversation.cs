using InWiki.Application.Messaging;
using InWiki.Core.Documents;
using Microsoft.EntityFrameworkCore;

namespace InWiki.Application.Chat.Commands;

/// <summary>Deletes one of the user's chats with all its messages.</summary>
public sealed record DeleteConversationCommand(Guid UserId, Guid ConversationId) : ICommand<Result>;

internal sealed class DeleteConversationHandler(IDbContextFactory<InWikiDbContext> dbFactory) : ICommandHandler<DeleteConversationCommand, Result>
{
    public async Task<Result> HandleAsync(DeleteConversationCommand command, CancellationToken ct)
    {
        await using var db = await dbFactory.CreateDbContextAsync(ct);
        var deleted = await db.Conversations
            .Where(c => c.Id == command.ConversationId && c.UserId == command.UserId)
            .ExecuteDeleteAsync(ct);
        return deleted == 0 ? Error.NotFound("Chat not found.") : Result.Success();
    }
}
