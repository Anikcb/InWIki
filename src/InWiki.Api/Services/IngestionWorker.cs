using InWiki.Application.Documents;
using InWiki.Application.Status;
using InWiki.Core.Documents;
using InWiki.Core.Ingestion;
using InWiki.Core.Retrieval;
using Microsoft.EntityFrameworkCore;

namespace InWiki.Api.Services;

/// <summary>Processes uploaded documents in the background, one at a time, so uploads return immediately.</summary>
public sealed class IngestionWorker(
    IngestionQueue queue,
    IngestionService ingestion,
    IDbContextFactory<InWikiDbContext> dbFactory,
    QdrantVectorStore vectorStore,
    AiStatus aiStatus,
    ILogger<IngestionWorker> logger) : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        await RequeueUnfinishedAsync(stoppingToken);
        await TidyVectorStoreAsync(stoppingToken);
        await aiStatus.WaitUntilReadyAsync(stoppingToken);

        await foreach (var documentId in queue.ReadAllAsync(stoppingToken))
        {
            // One document going wrong must not stop the others: an error escaping this loop would
            // end the background service, and with it the whole app.
            try
            {
                await ingestion.ProcessAsync(documentId, stoppingToken);
            }
            catch (Exception ex) when (ex is not OperationCanceledException || !stoppingToken.IsCancellationRequested)
            {
                logger.LogError(ex, "Processing document {Document} failed unexpectedly; moving on to the next one", documentId);
            }
        }
    }

    /// <summary>
    /// Brings the vector database in line with the saved documents, before any processing starts:
    /// <list type="bullet">
    /// <item>removes passages of documents that no longer exist (for example one deleted while it was
    /// being processed), so nothing deleted stays stored;</item>
    /// <item>labels every processed document's passages with who can use them, as saved. This updates
    /// passages from before access labels existed and repairs any label a crash left behind. Until it
    /// has run, unlabelled passages match no search (they stay hidden).</item>
    /// </list>
    /// Waits for Qdrant if it isn't up yet.
    /// </summary>
    private async Task TidyVectorStoreAsync(CancellationToken ct)
    {
        while (!ct.IsCancellationRequested)
        {
            try
            {
                await using var db = await dbFactory.CreateDbContextAsync(ct);
                var documents = await db.Documents
                    .Select(d => new { d.Id, d.Status, Access = new DocumentAccess(d.Visibility, d.PersonId) })
                    .ToListAsync(ct);

                var removed = await vectorStore.DeleteAllExceptAsync(documents.Select(d => d.Id).ToList(), ct);
                if (removed > 0) logger.LogInformation("Removed {Count} leftover passages of deleted documents", removed);

                await vectorStore.EnsureAccessIndexesAsync(ct);
                var ready = documents.Where(d => d.Status == DocumentStatus.Ready).ToList();
                foreach (var document in ready)
                {
                    await vectorStore.SetAccessAsync(document.Id, document.Access, ct);
                }

                logger.LogInformation("Checked who can use {Count} documents", ready.Count);
                return;
            }
            catch (Exception ex) when (ex is not OperationCanceledException)
            {
                logger.LogWarning("Couldn't label documents in Qdrant yet ({Message}); trying again in 10 seconds", ex.Message);
                await Task.Delay(TimeSpan.FromSeconds(10), ct);
            }
        }
    }

    /// <summary>Documents that were waiting or half done when the app stopped are processed again.</summary>
    private async Task RequeueUnfinishedAsync(CancellationToken ct)
    {
        await using var db = await dbFactory.CreateDbContextAsync(ct);
        var unfinished = await db.Documents
            .Where(d => d.Status == DocumentStatus.Queued || d.Status == DocumentStatus.Processing)
            .OrderBy(d => d.UploadedAt)
            .Select(d => d.Id)
            .ToListAsync(ct);
        unfinished.ForEach(queue.Enqueue);
    }
}
