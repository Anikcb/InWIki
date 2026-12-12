using InWiki.Application.Messaging;
using InWiki.Core.Documents;
using Microsoft.EntityFrameworkCore;

namespace InWiki.Application.Documents.Commands;

/// <summary>Queues a document that failed to process again. Does nothing for other documents.</summary>
public sealed record RetryDocumentCommand(Guid DocumentId) : ICommand<Result>;

internal sealed class RetryDocumentHandler(IDbContextFactory<InWikiDbContext> dbFactory, IngestionQueue queue)
    : ICommandHandler<RetryDocumentCommand, Result>
{
    public async Task<Result> HandleAsync(RetryDocumentCommand command, CancellationToken ct)
    {
        await using var db = await dbFactory.CreateDbContextAsync(ct);
        var document = await db.Documents.FindAsync([command.DocumentId], ct);
        if (document is not { Status: DocumentStatus.Failed }) return Result.Success();

        document.Status = DocumentStatus.Queued;
        document.Error = null;
        await db.SaveChangesAsync(ct);
        queue.Enqueue(document.Id);
        return Result.Success();
    }
}
