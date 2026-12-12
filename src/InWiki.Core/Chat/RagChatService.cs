using System.Runtime.CompilerServices;
using InWiki.Core.Retrieval;
using Microsoft.Extensions.AI;
using Microsoft.Extensions.Options;

namespace InWiki.Core.Chat;

/// <summary>The RAG flow: find the chunks most similar to the question, then ask the model to answer from them.</summary>
public sealed class RagChatService(
    IChatClient chatClient,
    EmbeddingService embeddings,
    QdrantVectorStore vectorStore,
    IOptions<InWikiOptions> options)
{
    public const string NotFoundAnswer =
        "I couldn't find anything about that in your documents. Try asking in a different way, or upload a document that covers it.";

    public async Task<IReadOnlyList<Source>> FindSourcesAsync(
        string question, IReadOnlyList<ChatTurn> history, CancellationToken ct)
    {
        var query = PromptBuilder.BuildSearchQuery(question, history);
        var vector = await embeddings.EmbedQueryAsync(query, ct);
        var chunks = await vectorStore.SearchAsync(vector, options.Value.TopK, options.Value.MinScore, ct);
        return chunks.Select((chunk, i) => new Source(i + 1, chunk)).ToList();
    }

    public async IAsyncEnumerable<string> StreamAnswerAsync(
        string question,
        IReadOnlyList<Source> sources,
        IReadOnlyList<ChatTurn> history,
        [EnumeratorCancellation] CancellationToken ct)
    {
        if (sources.Count == 0)
        {
            // Nothing relevant was found: don't let the model guess.
            yield return NotFoundAnswer;
            yield break;
        }

        var messages = PromptBuilder.Build(question, sources, history);
        var chatOptions = new ChatOptions { Temperature = 0.1f };
        await foreach (var update in chatClient.GetStreamingResponseAsync(messages, chatOptions, ct))
        {
            if (!string.IsNullOrEmpty(update.Text))
            {
                yield return update.Text;
            }
        }
    }
}
