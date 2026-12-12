using System.Net.ServerSentEvents;
using System.Runtime.CompilerServices;
using System.Text.Json;
using InWiki.Application.Chat;
using InWiki.Application.Messaging;
using InWiki.Application.Status;
using InWiki.Core.Chat;

namespace InWiki.Api.Endpoints;

public sealed record ChatRequest(string Question, List<ChatTurn>? History);

public static class ChatEndpoints
{
    public static void MapChatEndpoints(this IEndpointRouteBuilder app)
    {
        app.MapGet("/api/status", (ISender sender, CancellationToken ct) => sender.QueryAsync(new GetStatusQuery(), ct))
            .WithTags("Status")
            .RequireAuthorization();

        // Streams the answer as Server-Sent Events:
        //   "sources" once (the chunks found), then many "token" events, then "done" (cited numbers) or "error".
        app.MapPost("/api/chat", (ChatRequest request, ISender sender, CancellationToken ct) =>
        {
            if (string.IsNullOrWhiteSpace(request.Question))
            {
                return Results.BadRequest("Question is required.");
            }

            var events = sender.StreamAsync(new AskQuestionQuery(request.Question, request.History ?? []), ct);
            return TypedResults.ServerSentEvents(ToSse(events, ct));
        })
        .WithTags("Chat")
        .RequireAuthorization();
    }

    // Every payload is JSON, so text with line breaks survives the SSE format unchanged.
    private static async IAsyncEnumerable<SseItem<string>> ToSse(
        IAsyncEnumerable<ChatEvent> events, [EnumeratorCancellation] CancellationToken ct)
    {
        await foreach (var e in events.WithCancellation(ct))
        {
            yield return new SseItem<string>(JsonSerializer.Serialize(e.Data, JsonSerializerOptions.Web), e.Type);
        }
    }
}
