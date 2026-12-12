using System.Net.ServerSentEvents;
using System.Runtime.CompilerServices;
using System.Text.Json;
using InWiki.Api.Services;
using InWiki.Core.Chat;

namespace InWiki.Api.Endpoints;

public sealed record ChatRequest(string Question, List<ChatTurn>? History);

public sealed record SourceDto(int Number, Guid DocumentId, string FileName, int? Page, int ChunkIndex, string Text, float Score)
{
    public static SourceDto From(Source s) =>
        new(s.Number, s.Chunk.DocumentId, s.Chunk.FileName, s.Chunk.Page, s.Chunk.ChunkIndex, s.Chunk.Text, s.Chunk.Score);
}

public sealed record StatusDto(bool Ready, string Message, int ReadyDocuments);

public static class ChatEndpoints
{
    public static void MapChatEndpoints(this IEndpointRouteBuilder app)
    {
        app.MapGet("/api/status", async (AiStatus status, DocumentService documents, CancellationToken ct) =>
            new StatusDto(status.IsReady, status.Message, await documents.CountReadyAsync(ct)))
            .WithTags("Status")
            .RequireAuthorization();

        // Streams the answer as Server-Sent Events:
        //   "sources" once (the chunks found), then many "token" events, then "done" (cited numbers) or "error".
        app.MapPost("/api/chat", (ChatRequest request, RagChatService rag, ILogger<RagChatService> logger, CancellationToken ct) =>
        {
            if (string.IsNullOrWhiteSpace(request.Question))
            {
                return Results.BadRequest("Question is required.");
            }

            return TypedResults.ServerSentEvents(StreamAsync(request, rag, logger, ct));
        })
        .WithTags("Chat")
        .RequireAuthorization();
    }

    private static async IAsyncEnumerable<SseItem<string>> StreamAsync(
        ChatRequest request, RagChatService rag, ILogger logger, [EnumeratorCancellation] CancellationToken ct)
    {
        var question = request.Question.Trim();
        var history = request.History ?? [];

        IReadOnlyList<Source> sources;
        try
        {
            sources = await rag.FindSourcesAsync(question, history, ct);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            logger.LogError(ex, "Search failed");
            sources = [];
        }

        if (sources.Count == 0 && ct.IsCancellationRequested) yield break;
        yield return Event("sources", sources.Select(SourceDto.From));

        // C# can't yield inside a try/catch, so move through the stream by hand to catch model errors.
        var answer = "";
        var failed = false;
        var tokens = rag.StreamAnswerAsync(question, sources, history, ct).GetAsyncEnumerator(ct);
        try
        {
            while (true)
            {
                string token;
                try
                {
                    if (!await tokens.MoveNextAsync()) break;
                    token = tokens.Current;
                }
                catch (Exception ex) when (ex is not OperationCanceledException)
                {
                    logger.LogError(ex, "Failed to answer question");
                    failed = true;
                    break;
                }

                answer += token;
                yield return Event("token", token);
            }
        }
        finally
        {
            await tokens.DisposeAsync();
        }

        yield return failed
            ? Event("error", "Sorry, something went wrong while answering. Check that Ollama and Qdrant are running, then try again.")
            : Event("done", AnswerParser.CitedNumbers(answer, sources.Count));
    }

    // Every payload is JSON, so text with line breaks survives the SSE format unchanged.
    private static SseItem<string> Event<T>(string type, T data) =>
        new(JsonSerializer.Serialize(data, JsonSerializerOptions.Web), type);
}
