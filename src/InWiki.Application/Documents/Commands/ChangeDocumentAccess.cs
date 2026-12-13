using InWiki.Application.Messaging;
using InWiki.Core.Documents;
using InWiki.Core.Retrieval;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;

namespace InWiki.Application.Documents.Commands;

/// <summary>
/// Changes who can get answers from a document. The saved setting and the labels on its passages
/// in the vector database change together; if the labels can't be changed, nothing changes.
/// </summary>
public sealed record ChangeDocumentAccessCommand(Guid DocumentId, DocumentAccess Access) : ICommand<Result>;

internal sealed class ChangeDocumentAccessValidator : IValidator<ChangeDocumentAccessCommand>
{
    public Error? Validate(ChangeDocumentAccessCommand command) => DocumentAccessRules.Validate(command.Access);
}

internal sealed class ChangeDocumentAccessHandler(
    IDbContextFactory<InWikiDbContext> dbFactory,
    IDocumentAccessIndex index,
    ILogger<ChangeDocumentAccessHandler> logger) : ICommandHandler<ChangeDocumentAccessCommand, Result>
{
    public async Task<Result> HandleAsync(ChangeDocumentAccessCommand command, CancellationToken ct)
    {
        await using var db = await dbFactory.CreateDbContextAsync(ct);
        var document = await db.Documents.FindAsync([command.DocumentId], ct);
        if (document is null) return Error.NotFound("Document not found.");
        if (await DocumentAccessRules.CheckPersonAsync(db, command.Access, ct) is { } error) return error;

        var before = DocumentAccess.Of(document);
        if (before == command.Access) return Result.Success();

        // Save first, then label the passages: a document still being read picks up the saved setting
        // when it finishes (see IngestionService), so neither order of events leaves old labels behind.
        document.Visibility = command.Access.Visibility;
        document.PersonId = command.Access.PersonId;
        await db.SaveChangesAsync(ct);

        try
        {
            await index.SetAccessAsync(document.Id, command.Access, CancellationToken.None);
        }
        catch (Exception ex)
        {
            logger.LogError(ex, "Couldn't change who can use {Document}", document.Id);
            document.Visibility = before.Visibility;
            document.PersonId = before.PersonId;
            await db.SaveChangesAsync(CancellationToken.None);
            return Error.Conflict("Couldn't change who can use this document. Check that Qdrant is running, then try again.");
        }

        return Result.Success();
    }
}
