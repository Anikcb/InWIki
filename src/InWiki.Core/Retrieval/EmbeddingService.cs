using Microsoft.Extensions.AI;

namespace InWiki.Core.Retrieval;

/// <summary>
/// Turns text into vectors. nomic-embed-text works best when documents and
/// questions are marked with these prefixes; other models just ignore them.
/// </summary>
public sealed class EmbeddingService(IEmbeddingGenerator<string, Embedding<float>> generator)
{
    private const int BatchSize = 16;

    public async Task<IReadOnlyList<ReadOnlyMemory<float>>> EmbedDocumentsAsync(
        IReadOnlyList<string> texts, CancellationToken ct)
    {
        var vectors = new List<ReadOnlyMemory<float>>(texts.Count);
        foreach (var batch in texts.Chunk(BatchSize))
        {
            var embeddings = await generator.GenerateAsync(
                batch.Select(t => "search_document: " + t), cancellationToken: ct);
            vectors.AddRange(embeddings.Select(e => e.Vector));
        }

        return vectors;
    }

    public async Task<ReadOnlyMemory<float>> EmbedQueryAsync(string question, CancellationToken ct)
    {
        var embeddings = await generator.GenerateAsync(["search_query: " + question], cancellationToken: ct);
        return embeddings[0].Vector;
    }
}
