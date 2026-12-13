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
        await LabelAccessAsync(stoppingToken);
        await aiStatus.WaitUntilReadyAsync(stoppingToken);

        await foreach (var documentId in queue.ReadAllAsync(stoppingToken))
        {
            await ingestion.ProcessAsync(documentId, stoppingToken);
        }
    }

    /// <summary>
    /// Labels every processed document's passages in the vector database with who can use them, as
    /// saved. This brings passages from before access labels existed up to date, and repairs any label
    /// a crash left behind. Until it has run, unlabelled passages match no search (they stay hidden).
    /// Waits for Qdrant if it isn't up yet.
    /// </summary>
    private async Task LabelAccessAsync(CancellationToken ct)
    {
        while (!ct.IsCancellationRequested)
        {
            try
            {
                await using var db = await dbFactory.CreateDbContextAsync(ct);
                var documents = await db.Documents
                    .Where(d => d.Status == DocumentStatus.Ready)
                    .Select(d => new { d.Id, Access = new DocumentAccess(d.Visibility, d.PersonId) })
                    .ToListAsync(ct);

                await vectorStore.EnsureAccessIndexesAsync(ct);
                foreach (var document in documents)
                {
                    await vectorStore.SetAccessAsync(document.Id, document.Access, ct);
                }

                logger.LogInformation("Checked who can use {Count} documents", documents.Count);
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
