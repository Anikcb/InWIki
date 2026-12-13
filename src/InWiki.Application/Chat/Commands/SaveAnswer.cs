using InWiki.Application.Messaging;
using InWiki.Core.Chat;
using InWiki.Core.Documents;
using Microsoft.EntityFrameworkCore;

namespace InWiki.Application.Chat.Commands;

/// <summary>Saves a streamed answer, with its sources, once it is finished, failed or stopped.</summary>
public sealed record SaveAnswerCommand(
    Guid UserId,
    Guid ConversationId,
    string Text,
    IReadOnlyList<SourceResponse> Sources,
    IReadOnlyList<int> Cited,
    string? Error) : ICommand<Result>;

internal sealed class SaveAnswerHandler(IDbContextFactory<InWikiDbContext> dbFactory) : ICommandHandler<SaveAnswerCommand, Result>
{
    public async Task<Result> HandleAsync(SaveAnswerCommand command, CancellationToken ct)
    {
        await using var db = await dbFactory.CreateDbContextAsync(ct);
        var conversation = await db.Conversations.FirstOrDefaultAsync(c => c.Id == command.ConversationId && c.UserId == command.UserId, ct);
        // The chat may have been deleted while it was being answered.
        if (conversation is null) return Error.NotFound("Chat not found.");

        conversation.UpdatedAt = DateTime.UtcNow;
        db.ConversationMessages.Add(new ConversationMessage
        {
            ConversationId = conversation.Id,
            FromUser = false,
            Text = command.Text,
            SourcesJson = ChatJson.Write(command.Sources),
            CitedJson = ChatJson.Write(command.Cited),
            Error = command.Error,
        });
        await db.SaveChangesAsync(ct);
        return Result.Success();
    }
}
