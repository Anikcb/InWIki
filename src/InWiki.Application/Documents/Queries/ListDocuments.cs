using InWiki.Application.Messaging;
using InWiki.Core.Documents;
using Microsoft.EntityFrameworkCore;

namespace InWiki.Application.Documents.Queries;

/// <summary>All documents, newest first, with their processing status.</summary>
public sealed record ListDocumentsQuery : IQuery<IReadOnlyList<DocumentResponse>>;

internal sealed class ListDocumentsHandler(IDbContextFactory<InWikiDbContext> dbFactory)
    : IQueryHandler<ListDocumentsQuery, IReadOnlyList<DocumentResponse>>
{
    public async Task<IReadOnlyList<DocumentResponse>> HandleAsync(ListDocumentsQuery query, CancellationToken ct)
    {
        await using var db = await dbFactory.CreateDbContextAsync(ct);
        return await db.Documents
            .OrderByDescending(d => d.UploadedAt)
            .Select(d => DocumentResponse.Create(
                d.Id, d.FileName, d.Status, d.ChunkCount, d.SizeBytes, d.Error, d.UploadedAt,
                d.Visibility, d.PersonId, d.Person == null ? null : d.Person.Name))
            .ToListAsync(ct);
    }
}
