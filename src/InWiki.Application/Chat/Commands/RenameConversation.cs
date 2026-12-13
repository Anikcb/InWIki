using InWiki.Application.Messaging;
using InWiki.Core.Chat;
using InWiki.Core.Documents;
using Microsoft.EntityFrameworkCore;

namespace InWiki.Application.Chat.Commands;

public sealed record RenameConversationCommand(Guid UserId, Guid ConversationId, string Title) : ICommand<Result<ConversationSummary>>;

internal sealed class RenameConversationValidator : IValidator<RenameConversationCommand>
{
    public Error? Validate(RenameConversationCommand command) =>
        (command.Title?.Trim().Length ?? 0) is 0 or > Conversation.MaxTitleLength
            ? Error.Validation($"Enter a name of up to {Conversation.MaxTitleLength} characters.")
            : null;
}

internal sealed class RenameConversationHandler(IDbContextFactory<InWikiDbContext> dbFactory)
    : ICommandHandler<RenameConversationCommand, Result<ConversationSummary>>
{
    public async Task<Result<ConversationSummary>> HandleAsync(RenameConversationCommand command, CancellationToken ct)
    {
        await using var db = await dbFactory.CreateDbContextAsync(ct);
        var conversation = await db.Conversations.FirstOrDefaultAsync(c => c.Id == command.ConversationId && c.UserId == command.UserId, ct);
        if (conversation is null) return Error.NotFound("Chat not found.");

        // Renaming doesn't change UpdatedAt, so the chat keeps its place in the list.
        conversation.Title = command.Title.Trim();
        await db.SaveChangesAsync(ct);
        return new ConversationSummary(conversation.Id, conversation.Title, DateTime.SpecifyKind(conversation.UpdatedAt, DateTimeKind.Utc));
    }
}
