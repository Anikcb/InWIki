using InWiki.Application.Documents;
using InWiki.Application.Status;
using InWiki.Core.Documents;
using InWiki.Core.Ingestion;
using Microsoft.EntityFrameworkCore;

namespace InWiki.Api.Services;

/// <summary>Processes uploaded documents in the background, one at a time, so uploads return immediately.</summary>
public sealed class IngestionWorker(
    IngestionQueue queue,
    IngestionService ingestion,
    IDbContextFactory<InWikiDbContext> dbFactory,
    AiStatus aiStatus) : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        await RequeueUnfinishedAsync(stoppingToken);
        await aiStatus.WaitUntilReadyAsync(stoppingToken);

        await foreach (var documentId in queue.ReadAllAsync(stoppingToken))
        {
            await ingestion.ProcessAsync(documentId, stoppingToken);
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
