using InWiki.Core.Users;

namespace InWiki.Core.Chat;

/// <summary>One chat of one user. Only that user can see it.</summary>
public sealed class Conversation
{
    public const int MaxTitleLength = 100;

    public Guid Id { get; set; } = Guid.NewGuid();
    public Guid UserId { get; set; }

    /// <summary>Starts as the first question; the user can rename it.</summary>
    public required string Title { get; set; }

    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;

    /// <summary>When the last message was added, so the newest chats are listed first.</summary>
    public DateTime UpdatedAt { get; set; } = DateTime.UtcNow;

    public List<ConversationMessage> Messages { get; set; } = [];
}

/// <summary>A question or an answer in a conversation.</summary>
public sealed class ConversationMessage
{
    /// <summary>Increasing number, which also keeps the messages in order.</summary>
    public long Id { get; set; }

    public Guid ConversationId { get; set; }
    public bool FromUser { get; set; }
    public required string Text { get; set; }

    /// <summary>
    /// For answers: the passages found, as JSON. A copy is kept so the citations of an old answer
    /// still open after documents change.
    /// </summary>
    public string? SourcesJson { get; set; }

    /// <summary>For answers: the source numbers the answer cited, as JSON.</summary>
    public string? CitedJson { get; set; }

    /// <summary>For answers that failed or were stopped: what went wrong.</summary>
    public string? Error { get; set; }

    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
}
