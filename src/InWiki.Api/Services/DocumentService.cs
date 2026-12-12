using InWiki.Core;
using InWiki.Core.Documents;
using InWiki.Core.Retrieval;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;

namespace InWiki.Api.Services;

/// <summary>Upload, list and delete documents.</summary>
public sealed class DocumentService(
    IDbContextFactory<InWikiDbContext> dbFactory,
    DocumentStorage storage,
    QdrantVectorStore vectorStore,
    IngestionQueue queue,
    IOptions<InWikiOptions> options)
{
    public long MaxUploadBytes => options.Value.MaxUploadBytes;

    public async Task<List<Document>> ListAsync(CancellationToken ct = default)
    {
        await using var db = await dbFactory.CreateDbContextAsync(ct);
        return await db.Documents.AsNoTracking().OrderByDescending(d => d.UploadedAt).ToListAsync(ct);
    }

    public async Task<int> CountReadyAsync(CancellationToken ct = default)
    {
        await using var db = await dbFactory.CreateDbContextAsync(ct);
        return await db.Documents.CountAsync(d => d.Status == DocumentStatus.Ready, ct);
    }

    public async Task<Document?> FindAsync(Guid id, CancellationToken ct = default)
    {
        await using var db = await dbFactory.CreateDbContextAsync(ct);
        return await db.Documents.AsNoTracking().FirstOrDefaultAsync(d => d.Id == id, ct);
    }

    public async Task UploadAsync(string fileName, long size, Stream content, CancellationToken ct = default)
    {
        if (!DocumentStorage.IsSupported(fileName))
        {
            throw new InvalidOperationException($"{fileName}: only PDF, TXT and MD files are supported.");
        }

        var document = new Document
        {
            FileName = Path.GetFileName(fileName),
            StoredFileName = "",
            ContentType = DocumentStorage.SupportedTypes[Path.GetExtension(fileName)],
            SizeBytes = size,
        };
        document.StoredFileName = await storage.SaveAsync(document.Id, fileName, content, ct);

        await using var db = await dbFactory.CreateDbContextAsync(ct);
        db.Documents.Add(document);
        await db.SaveChangesAsync(ct);
        queue.Enqueue(document.Id);
    }

    public async Task RetryAsync(Guid id, CancellationToken ct = default)
    {
        await using var db = await dbFactory.CreateDbContextAsync(ct);
        var document = await db.Documents.FindAsync([id], ct);
        if (document is not { Status: DocumentStatus.Failed }) return;
        document.Status = DocumentStatus.Queued;
        document.Error = null;
        await db.SaveChangesAsync(ct);
        queue.Enqueue(id);
    }

    public async Task DeleteAsync(Guid id, CancellationToken ct = default)
    {
        await using var db = await dbFactory.CreateDbContextAsync(ct);
        var document = await db.Documents.FindAsync([id], ct);
        if (document is null || document.Status == DocumentStatus.Processing) return;

        await vectorStore.DeleteDocumentAsync(id, ct);
        storage.Delete(document.StoredFileName);
        db.Documents.Remove(document);
        await db.SaveChangesAsync(ct);
    }
}
