using InWiki.Application.Messaging;
using InWiki.Core.Chat;
using InWiki.Core.Documents;
using Microsoft.EntityFrameworkCore;

namespace InWiki.Application.Chat.Commands;

/// <summary>What the answer needs: which chat it belongs to and the earlier messages.</summary>
public sealed record ChatTurnStarted(Guid ConversationId, string Title, IReadOnlyList<ChatTurn> History);

/// <summary>
/// Saves a question, in a new chat (no id) or in one of the user's chats, before it is answered.
/// The earlier messages come from the database, not from the browser, so they can't be faked.
/// </summary>
public sealed record StartChatTurnCommand(Guid UserId, Guid? ConversationId, string Question) : ICommand<Result<ChatTurnStarted>>;

internal sealed class StartChatTurnValidator : IValidator<StartChatTurnCommand>
{
    public const int MaxQuestionLength = 2000;

    public Error? Validate(StartChatTurnCommand command) =>
        string.IsNullOrWhiteSpace(command.Question) ? Error.Validation("Question is required.")
        : command.Question.Trim().Length > MaxQuestionLength ? Error.Validation($"Ask a question of up to {MaxQuestionLength} characters.")
        : null;
}

internal sealed class StartChatTurnHandler(IDbContextFactory<InWikiDbContext> dbFactory)
    : ICommandHandler<StartChatTurnCommand, Result<ChatTurnStarted>>
{
    // The prompt only uses the last few turns, so there is no need to load a long chat.
    private const int HistoryMessages = 2 * PromptBuilder.HistoryTurns;

    public async Task<Result<ChatTurnStarted>> HandleAsync(StartChatTurnCommand command, CancellationToken ct)
    {
        var question = command.Question.Trim();
        await using var db = await dbFactory.CreateDbContextAsync(ct);

        Conversation? conversation;
        List<ChatTurn> history = [];
        if (command.ConversationId is { } id)
        {
            // Someone else's chat is "not found", not "forbidden": it doesn't say the chat exists.
            conversation = await db.Conversations.FirstOrDefaultAsync(c => c.Id == id && c.UserId == command.UserId, ct);
            if (conversation is null) return Error.NotFound("Chat not found.");

            var recent = await db.ConversationMessages
                .Where(m => m.ConversationId == id && m.Error == null)
                .OrderByDescending(m => m.Id)
                .Take(HistoryMessages)
                .Select(m => new ChatTurn(m.FromUser, m.Text))
                .ToListAsync(ct);
            recent.Reverse();
            history = recent;
        }
        else
        {
            conversation = new Conversation { UserId = command.UserId, Title = ChatJson.TitleFrom(question) };
            db.Conversations.Add(conversation);
        }

        conversation.UpdatedAt = DateTime.UtcNow;
        db.ConversationMessages.Add(new ConversationMessage { ConversationId = conversation.Id, FromUser = true, Text = question });
        await db.SaveChangesAsync(ct);

        return new ChatTurnStarted(conversation.Id, conversation.Title, history);
    }
}
