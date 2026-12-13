using InWiki.Core.Documents;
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

/// <summary>Changes who can use a document's passages in search.</summary>
public interface IDocumentAccessIndex
{
    Task SetAccessAsync(Guid documentId, DocumentAccess access, CancellationToken ct);
}

/// <summary>
/// Stores chunk vectors in Qdrant and searches them. Every passage carries who may use it
/// (<see cref="VisibilityKey"/>, <see cref="PersonKey"/>), and every search is filtered by the asker,
/// so passages they may not see never reach the model.
/// </summary>
public sealed class QdrantVectorStore(QdrantClient client, IOptions<InWikiOptions> options) : IDocumentAccessIndex
{
    public const string VisibilityKey = "visibility";
    public const string PersonKey = "personId";

    private readonly string _collection = options.Value.CollectionName;
    private readonly SemaphoreSlim _createLock = new(1, 1);
    private bool _collectionReady;

    public async Task UpsertAsync(
        Guid documentId,
        string fileName,
        DocumentAccess access,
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
            foreach (var (key, value) in AccessPayload(access))
            {
                point.Payload[key] = value;
            }
            if (chunk.Page is int page)
            {
                point.Payload["page"] = page;
            }

            points.Add(point);
        }

        await client.UpsertAsync(_collection, points, cancellationToken: ct);
    }

    public async Task<IReadOnlyList<RetrievedChunk>> SearchAsync(
        ReadOnlyMemory<float> vector, int limit, float minScore, SearchScope scope, CancellationToken ct)
    {
        if (!await client.CollectionExistsAsync(_collection, ct))
        {
            return [];
        }

        var results = await client.QueryAsync(
            _collection,
            query: vector.ToArray(),
            filter: FilterFor(scope),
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

    public async Task SetAccessAsync(Guid documentId, DocumentAccess access, CancellationToken ct)
    {
        if (!await client.CollectionExistsAsync(_collection, ct)) return;
        await client.SetPayloadAsync(
            _collection,
            AccessPayload(access),
            filter: MatchKeyword("documentId", documentId.ToString()),
            wait: true,
            cancellationToken: ct);
    }

    /// <summary>
    /// Removes every passage whose document is not in <paramref name="documentIds"/>: leftovers of
    /// deleted documents. Returns how many were removed. Only safe while no document is being processed.
    /// </summary>
    public async Task<ulong> DeleteAllExceptAsync(IReadOnlyList<Guid> documentIds, CancellationToken ct)
    {
        if (!await client.CollectionExistsAsync(_collection, ct)) return 0;

        var leftovers = new Filter();
        if (documentIds.Count > 0)
        {
            leftovers.MustNot.Add(Match("documentId", documentIds.Select(id => id.ToString()).ToList()));
        }

        var count = await client.CountAsync(_collection, leftovers, exact: true, cancellationToken: ct);
        if (count > 0)
        {
            await client.DeleteAsync(_collection, leftovers, wait: true, cancellationToken: ct);
        }

        return count;
    }

    /// <summary>Adds the search indexes for the access fields to a collection made before they existed.</summary>
    public async Task EnsureAccessIndexesAsync(CancellationToken ct)
    {
        if (!await client.CollectionExistsAsync(_collection, ct)) return;
        await client.CreatePayloadIndexAsync(_collection, VisibilityKey, PayloadSchemaType.Keyword, cancellationToken: ct);
        await client.CreatePayloadIndexAsync(_collection, PersonKey, PayloadSchemaType.Keyword, cancellationToken: ct);
    }

    /// <summary>
    /// The passages one asker may use. A passage without access fields (from before they existed)
    /// matches nothing, so a gap fails closed: hidden, never shown to the wrong person.
    /// </summary>
    public static Filter FilterFor(SearchScope scope)
    {
        var filter = new Filter();
        filter.Should.Add(MatchKeyword(VisibilityKey, VisibilityValue(DocumentVisibility.Everyone)));
        if (scope.IncludeManagerDocuments)
        {
            filter.Should.Add(MatchKeyword(VisibilityKey, VisibilityValue(DocumentVisibility.Managers)));
        }

        filter.Should.Add(new Condition
        {
            Filter = new Filter
            {
                Must =
                {
                    MatchKeyword(VisibilityKey, VisibilityValue(DocumentVisibility.Person)),
                    MatchKeyword(PersonKey, scope.UserId.ToString()),
                },
            },
        });
        return filter;
    }

    public static Dictionary<string, Value> AccessPayload(DocumentAccess access) => new()
    {
        [VisibilityKey] = VisibilityValue(access.Visibility),
        // Only a personal document names a person; the others name nobody.
        [PersonKey] = access.Visibility == DocumentVisibility.Person ? access.PersonId?.ToString() ?? "" : "",
    };

    private static string VisibilityValue(DocumentVisibility visibility) => visibility.ToString().ToLowerInvariant();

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
                await client.CreatePayloadIndexAsync(
                    _collection, VisibilityKey, PayloadSchemaType.Keyword, cancellationToken: ct);
                await client.CreatePayloadIndexAsync(
                    _collection, PersonKey, PayloadSchemaType.Keyword, cancellationToken: ct);
            }

            _collectionReady = true;
        }
        finally
        {
            _createLock.Release();
        }
    }
}
