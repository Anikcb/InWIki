using System.Text.Json;
using InWiki.Core.Chat;

namespace InWiki.Application.Chat;

/// <summary>A chat in the list: enough to show and open it.</summary>
public sealed record ConversationSummary(Guid Id, string Title, DateTime UpdatedAt);

public sealed record ConversationMessageResponse(
    long Id,
    bool FromUser,
    string Text,
    IReadOnlyList<SourceResponse> Sources,
    IReadOnlyList<int> Cited,
    string? Error,
    DateTime CreatedAt)
{
    public static ConversationMessageResponse From(ConversationMessage m) => new(
        m.Id,
        m.FromUser,
        m.Text,
        ChatJson.Read<List<SourceResponse>>(m.SourcesJson) ?? [],
        ChatJson.Read<List<int>>(m.CitedJson) ?? [],
        m.Error,
        DateTime.SpecifyKind(m.CreatedAt, DateTimeKind.Utc));
}

/// <summary>A whole chat, to show it again.</summary>
public sealed record ConversationResponse(Guid Id, string Title, DateTime UpdatedAt, IReadOnlyList<ConversationMessageResponse> Messages);

internal static class ChatJson
{
    public static string? Write<T>(T? value) => value is null ? null : JsonSerializer.Serialize(value, JsonSerializerOptions.Web);

    public static T? Read<T>(string? json) => string.IsNullOrEmpty(json) ? default : JsonSerializer.Deserialize<T>(json, JsonSerializerOptions.Web);

    /// <summary>The first question, shortened to fit as a title.</summary>
    public static string TitleFrom(string question)
    {
        var oneLine = string.Join(' ', question.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries));
        const int max = 60;
        return oneLine.Length <= max ? oneLine : oneLine[..(max - 1)].TrimEnd() + "…";
    }
}
