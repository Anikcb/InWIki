using System.Text;
using Microsoft.Extensions.AI;

namespace InWiki.Core.Chat;

/// <summary>Builds the messages sent to the model: rules, numbered sources, history and the question.</summary>
public static class PromptBuilder
{
    public const string SystemPrompt =
        """
        You are InWiki, an assistant that answers questions about a company's internal documents.

        Rules:
        - Answer using ONLY the numbered sources you are given. Do not use outside knowledge.
        - After each fact, cite the source it came from with its number in square brackets, like [1] or [2].
        - If the sources do not contain the answer, say you could not find it in the documents. Do not guess.
        - Start directly with the answer, without an introduction like "Here is the answer".
        - Keep answers short and clear. Use plain sentences or a short list.
        """;

    public const string CitationReminder =
        "Answer using only the sources above. After every fact, add the number of its source in square brackets, " +
        "for example: \"Employees get 10 sick days per year [2].\"";

    /// <summary>How many earlier messages to include so follow-up questions make sense.</summary>
    public const int HistoryTurns = 6;

    public static List<ChatMessage> Build(string question, IReadOnlyList<Source> sources, IReadOnlyList<ChatTurn> history)
    {
        var messages = new List<ChatMessage> { new(ChatRole.System, SystemPrompt) };

        foreach (var turn in history.TakeLast(HistoryTurns))
        {
            messages.Add(new ChatMessage(turn.FromUser ? ChatRole.User : ChatRole.Assistant, turn.Text));
        }

        var prompt = new StringBuilder("Sources:\n\n");
        foreach (var source in sources)
        {
            var chunk = source.Chunk;
            var location = chunk.Page is int page ? $"page {page}" : $"part {chunk.ChunkIndex + 1}";
            prompt.Append($"[{source.Number}] {chunk.FileName}, {location}\n{chunk.Text}\n\n");
        }

        prompt.Append($"Question: {question}\n\n");
        // Small models forget rules from the system prompt, so repeat the key one next to the question.
        prompt.Append(CitationReminder);
        messages.Add(new ChatMessage(ChatRole.User, prompt.ToString()));
        return messages;
    }

    /// <summary>
    /// The text to search with. A follow-up like "and for part-time staff?" means little alone,
    /// so the previous question is added to it. Small talk like "hi" says nothing about the topic, so it is skipped.
    /// </summary>
    public static string BuildSearchQuery(string question, IReadOnlyList<ChatTurn> history)
    {
        var previousQuestion = history.LastOrDefault(t => t.FromUser && !SmallTalk.IsSmallTalk(t.Text))?.Text;
        return previousQuestion is null ? question : $"{previousQuestion}\n{question}";
    }
}
