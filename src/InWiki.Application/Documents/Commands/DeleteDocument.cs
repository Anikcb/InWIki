using InWiki.Application.Messaging;
using InWiki.Core.Documents;
using InWiki.Core.Retrieval;
using Microsoft.EntityFrameworkCore;

namespace InWiki.Application.Documents.Commands;

/// <summary>
/// Deletes a document with its file and its vectors, so answers stop citing it. A document that is
/// being processed right now is left alone; it can be deleted once it is done.
/// </summary>
public sealed record DeleteDocumentCommand(Guid DocumentId) : ICommand<Result>;

internal sealed class DeleteDocumentHandler(
    IDbContextFactory<InWikiDbContext> dbFactory,
    DocumentStorage storage,
    QdrantVectorStore vectorStore) : ICommandHandler<DeleteDocumentCommand, Result>
{
    public async Task<Result> HandleAsync(DeleteDocumentCommand command, CancellationToken ct)
    {
        await using var db = await dbFactory.CreateDbContextAsync(ct);
        var document = await db.Documents.FindAsync([command.DocumentId], ct);
        if (document is null || document.Status == DocumentStatus.Processing) return Result.Success();

        await vectorStore.DeleteDocumentAsync(document.Id, ct);
        storage.Delete(document.StoredFileName);
        db.Documents.Remove(document);
        await db.SaveChangesAsync(ct);
        return Result.Success();
    }
}
