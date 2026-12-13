using InWiki.Core.Documents;
using InWiki.Core.Retrieval;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace InWiki.Core.Ingestion;

/// <summary>Reads a stored document, chunks and embeds it, and saves the vectors.</summary>
public sealed class IngestionService(
    IDbContextFactory<InWikiDbContext> dbFactory,
    DocumentStorage storage,
    EmbeddingService embeddings,
    QdrantVectorStore vectorStore,
    IOptions<InWikiOptions> options,
    ILogger<IngestionService> logger)
{
    public async Task ProcessAsync(Guid documentId, CancellationToken ct)
    {
        try
        {
            await ProcessDocumentAsync(documentId, ct);
        }
        catch (DbUpdateConcurrencyException)
        {
            // The document was deleted while it was being processed. Its row and file are gone, but
            // passages saved meanwhile would stay in the vector database: remove them too.
            logger.LogInformation("Document {Document} was deleted while being processed; removing its passages", documentId);
            await vectorStore.DeleteDocumentAsync(documentId, CancellationToken.None);
        }
    }

    private async Task ProcessDocumentAsync(Guid documentId, CancellationToken ct)
    {
        await using var db = await dbFactory.CreateDbContextAsync(ct);
        var document = await db.Documents.FindAsync([documentId], ct);
        if (document is null) return;

        document.Status = DocumentStatus.Processing;
        document.Error = null;
        await db.SaveChangesAsync(ct);

        try
        {
            // Remove vectors from an earlier attempt so a retry doesn't duplicate them.
            await vectorStore.DeleteDocumentAsync(document.Id, ct);

            var pages = await TextExtractor.ExtractAsync(storage.GetPath(document.StoredFileName), ct);
            var chunks = TextChunker.Chunk(pages, options.Value.ChunkSize, options.Value.ChunkOverlap);
            var vectors = await embeddings.EmbedDocumentsAsync(chunks.Select(c => c.Text).ToList(), ct);
            await vectorStore.UpsertAsync(document.Id, document.FileName, DocumentAccess.Of(document), chunks, vectors, ct);

            // Who can use the document may have changed while it was being read: label the passages
            // with what is saved now. (A change made after this updates the passages itself.)
            var current = await db.Documents.AsNoTracking()
                .Where(d => d.Id == document.Id)
                .Select(d => new DocumentAccess(d.Visibility, d.PersonId))
                .FirstOrDefaultAsync(ct);
            if (current is not null && current != DocumentAccess.Of(document))
            {
                await vectorStore.SetAccessAsync(document.Id, current, ct);
            }

            document.Status = DocumentStatus.Ready;
            document.ChunkCount = chunks.Count;
            logger.LogInformation("Ingested {File} into {Chunks} chunks", document.FileName, chunks.Count);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            logger.LogError(ex, "Failed to ingest {File}", document.FileName);
            document.Status = DocumentStatus.Failed;
            document.Error = ex.Message;
        }

        document.ProcessedAt = DateTime.UtcNow;
        await db.SaveChangesAsync(CancellationToken.None);
    }
}
