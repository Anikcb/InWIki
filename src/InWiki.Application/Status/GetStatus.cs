using InWiki.Application.Messaging;
using InWiki.Core.Documents;
using Microsoft.EntityFrameworkCore;

namespace InWiki.Application.Status;

public sealed record StatusResponse(bool Ready, string Message, int ReadyDocuments);

/// <summary>Whether the AI models are ready and how many documents can be searched. Shown as a banner.</summary>
public sealed record GetStatusQuery : IQuery<StatusResponse>;

internal sealed class GetStatusHandler(AiStatus aiStatus, IDbContextFactory<InWikiDbContext> dbFactory)
    : IQueryHandler<GetStatusQuery, StatusResponse>
{
    public async Task<StatusResponse> HandleAsync(GetStatusQuery query, CancellationToken ct)
    {
        await using var db = await dbFactory.CreateDbContextAsync(ct);
        var ready = await db.Documents.CountAsync(d => d.Status == DocumentStatus.Ready, ct);
        return new StatusResponse(aiStatus.IsReady, aiStatus.Message, ready);
    }
}
