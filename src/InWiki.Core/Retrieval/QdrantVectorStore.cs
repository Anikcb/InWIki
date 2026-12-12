using InWiki.Core.Ingestion;
using Microsoft.Extensions.Options;
using Qdrant.Client;
using Qdrant.Client.Grpc;
using static Qdrant.Client.Grpc.Conditions;

namespace InWiki.Core.Retrieval;

/// <summary>A chunk found by vector search, with how similar it is to the question.</summary>
public sealed record RetrievedChunk(
    Guid DocumentId,
    string FileName,
    int? Page,
    int ChunkIndex,
    string Text,
    float Score);

/// <summary>Stores chunk vectors in Qdrant and searches them.</summary>
public sealed class QdrantVectorStore(QdrantClient client, IOptions<InWikiOptions> options)
{
    private readonly string _collection = options.Value.CollectionName;
    private readonly SemaphoreSlim _createLock = new(1, 1);
    private bool _collectionReady;

    public async Task UpsertAsync(
        Guid documentId,
        string fileName,
        IReadOnlyList<TextChunk> chunks,
        IReadOnlyList<ReadOnlyMemory<float>> vectors,
        CancellationToken ct)
    {
        if (chunks.Count == 0) return;
        await EnsureCollectionAsync((ulong)vectors[0].Length, ct);

        var points = new List<PointStruct>(chunks.Count);
        for (var i = 0; i < chunks.Count; i++)
        {
            var chunk = chunks[i];
            var point = new PointStruct
            {
                Id = Guid.NewGuid(),
                Vectors = vectors[i].ToArray(),
                Payload =
                {
                    ["documentId"] = documentId.ToString(),
                    ["fileName"] = fileName,
                    ["chunkIndex"] = chunk.Index,
                    ["text"] = chunk.Text,
                },
            };
            if (chunk.Page is int page)
            {
                point.Payload["page"] = page;
            }

            points.Add(point);
        }

        await client.UpsertAsync(_collection, points, cancellationToken: ct);
    }

    public async Task<IReadOnlyList<RetrievedChunk>> SearchAsync(
        ReadOnlyMemory<float> vector, int limit, float minScore, CancellationToken ct)
    {
        if (!await client.CollectionExistsAsync(_collection, ct))
        {
            return [];
        }

        var results = await client.QueryAsync(
            _collection,
            query: vector.ToArray(),
            limit: (ulong)limit,
            scoreThreshold: minScore,
            payloadSelector: true,
            cancellationToken: ct);

        return results.Select(r => new RetrievedChunk(
            Guid.Parse(r.Payload["documentId"].StringValue),
            r.Payload["fileName"].StringValue,
            r.Payload.TryGetValue("page", out var page) ? (int)page.IntegerValue : null,
            (int)r.Payload["chunkIndex"].IntegerValue,
            r.Payload["text"].StringValue,
            r.Score)).ToList();
    }

    public async Task DeleteDocumentAsync(Guid documentId, CancellationToken ct)
    {
        if (await client.CollectionExistsAsync(_collection, ct))
        {
            await client.DeleteAsync(_collection, MatchKeyword("documentId", documentId.ToString()), cancellationToken: ct);
        }
    }

    private async Task EnsureCollectionAsync(ulong dimensions, CancellationToken ct)
    {
        if (_collectionReady) return;
        await _createLock.WaitAsync(ct);
        try
        {
            if (!await client.CollectionExistsAsync(_collection, ct))
            {
                await client.CreateCollectionAsync(
                    _collection,
                    new VectorParams { Size = dimensions, Distance = Distance.Cosine },
                    cancellationToken: ct);
                await client.CreatePayloadIndexAsync(
                    _collection, "documentId", PayloadSchemaType.Keyword, cancellationToken: ct);
            }

            _collectionReady = true;
        }
        finally
        {
            _createLock.Release();
        }
    }
}
