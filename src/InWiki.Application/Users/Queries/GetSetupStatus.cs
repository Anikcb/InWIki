using InWiki.Application.Email;
using InWiki.Application.Messaging;
using InWiki.Core.Documents;
using Microsoft.EntityFrameworkCore;

namespace InWiki.Application.Users.Queries;

/// <summary>Whether the first admin is still missing, and whether email (invitations, "forgot password") works.</summary>
public sealed record SetupStatusResponse(bool SetupRequired, bool EmailEnabled);

/// <summary>Whether InWiki still needs its first admin. The sign-in page shows the setup form if so.</summary>
public sealed record GetSetupStatusQuery : IQuery<SetupStatusResponse>;

internal sealed class GetSetupStatusHandler(IDbContextFactory<InWikiDbContext> dbFactory, IEmailSender email)
    : IQueryHandler<GetSetupStatusQuery, SetupStatusResponse>
{
    public async Task<SetupStatusResponse> HandleAsync(GetSetupStatusQuery query, CancellationToken ct)
    {
        await using var db = await dbFactory.CreateDbContextAsync(ct);
        return new SetupStatusResponse(!await db.Users.AnyAsync(ct), email.IsConfigured);
    }
}
