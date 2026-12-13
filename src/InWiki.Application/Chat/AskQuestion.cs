using System.Runtime.CompilerServices;
using InWiki.Application.Messaging;
using InWiki.Core.Chat;
using InWiki.Core.Documents;
using Microsoft.Extensions.Logging;

namespace InWiki.Application.Chat;

/// <summary>A passage the answer is based on, shown under the answer as a numbered citation.</summary>
public sealed record SourceResponse(int Number, Guid DocumentId, string FileName, int? Page, int ChunkIndex, string Text, float Score)
{
    public static SourceResponse From(Source s) =>
        new(s.Number, s.Chunk.DocumentId, s.Chunk.FileName, s.Chunk.Page, s.Chunk.ChunkIndex, s.Chunk.Text, s.Chunk.Score);
}

/// <summary>
/// One piece of a streamed answer. The API sends each as a Server-Sent Event named <see cref="Type"/>:
/// "sources" once, then many "token" events, then "done" (the cited numbers) or "error".
/// </summary>
public sealed record ChatEvent(string Type, object Data)
{
    public static ChatEvent Sources(IEnumerable<SourceResponse> sources) => new("sources", sources.ToList());
    public static ChatEvent Token(string text) => new("token", text);
    public static ChatEvent Done(IReadOnlyList<int> citedNumbers) => new("done", citedNumbers);
    public static ChatEvent Failed(string message) => new("error", message);
}

/// <summary>
/// Answers a question from the documents (RAG): find the passages most like the question, then let
/// the model write an answer from them. Greetings and "what can you do?" get a fixed reply instead.
/// It is a query: it reads documents and changes nothing.
/// </summary>
/// <param name="Scope">Which documents the asker may get answers from, from their sign-in.</param>
/// <param name="UserName">The asker's name, used to greet them.</param>
/// <param name="ShowSources">
/// False for Members: they get only the answer. No passages, file names or citation numbers are
/// sent to them, so documents stay behind a wall even for someone calling the API directly.
/// </param>
public sealed record AskQuestionQuery(
    string Question, IReadOnlyList<ChatTurn> History, SearchScope Scope, string? UserName = null, bool ShowSources = true)
    : IStreamQuery<ChatEvent>;

internal sealed class AskQuestionHandler(RagChatService rag, ILogger<AskQuestionHandler> logger)
    : IStreamQueryHandler<AskQuestionQuery, ChatEvent>
{
    public const string FailedMessage =
        "Sorry, something went wrong while answering. Check that Ollama and Qdrant are running, then try again.";

    public async IAsyncEnumerable<ChatEvent> HandleAsync(AskQuestionQuery query, [EnumeratorCancellation] CancellationToken ct)
    {
        var question = query.Question.Trim();

        // "Hi" or "what can you do?" isn't in the documents: answer it directly, without a search.
        var firstName = query.UserName?.Split(' ', StringSplitOptions.RemoveEmptyEntries).FirstOrDefault();
        if (SmallTalk.Reply(question, firstName, query.ShowSources) is { } reply)
        {
            yield return ChatEvent.Sources([]);
            yield return ChatEvent.Token(reply);
            yield return ChatEvent.Done([]);
            yield break;
        }

        IReadOnlyList<Source> sources;
        try
        {
            sources = await rag.FindSourcesAsync(question, query.History, query.Scope, ct);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            logger.LogError(ex, "Search failed");
            sources = [];
        }

        if (sources.Count == 0 && ct.IsCancellationRequested) yield break;
        yield return ChatEvent.Sources(query.ShowSources ? sources.Select(SourceResponse.From) : []);
        var filter = query.ShowSources ? null : new Citations.StreamFilter();

        // C# can't yield inside a try/catch, so move through the stream by hand to catch model errors.
        var answer = "";
        var failed = false;
        var tokens = rag.StreamAnswerAsync(question, sources, query.History, ct).GetAsyncEnumerator(ct);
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
                var shown = filter is null ? token : filter.Push(token);
                if (shown.Length > 0) yield return ChatEvent.Token(shown);
            }
        }
        finally
        {
            await tokens.DisposeAsync();
        }

        if (filter?.Flush() is { Length: > 0 } rest) yield return ChatEvent.Token(rest);

        if (failed) yield return ChatEvent.Failed(FailedMessage);
        else yield return ChatEvent.Done(query.ShowSources ? AnswerParser.CitedNumbers(answer, sources.Count) : []);
    }
}
