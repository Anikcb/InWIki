using InWiki.Application.Messaging;
using InWiki.Core.Documents;
using Microsoft.EntityFrameworkCore;

namespace InWiki.Application.Documents.Queries;

public sealed record DocumentFile(string Path, string ContentType, string FileName);

/// <summary>Where the original uploaded file is, so the API can send it.</summary>
public sealed record GetDocumentFileQuery(Guid DocumentId) : IQuery<Result<DocumentFile>>;

internal sealed class GetDocumentFileHandler(IDbContextFactory<InWikiDbContext> dbFactory, DocumentStorage storage)
    : IQueryHandler<GetDocumentFileQuery, Result<DocumentFile>>
{
    public async Task<Result<DocumentFile>> HandleAsync(GetDocumentFileQuery query, CancellationToken ct)
    {
        await using var db = await dbFactory.CreateDbContextAsync(ct);
        var file = await db.Documents
            .Where(d => d.Id == query.DocumentId)
            .Select(d => new { d.StoredFileName, d.ContentType, d.FileName })
            .FirstOrDefaultAsync(ct);
        return file is null
            ? Error.NotFound("Document not found.")
            : new DocumentFile(storage.GetPath(file.StoredFileName), file.ContentType, file.FileName);
    }
}
