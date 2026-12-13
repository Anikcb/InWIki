using InWiki.Application.Documents.Commands;
using InWiki.Application.Documents.Queries;
using InWiki.Application.Messaging;
using InWiki.Core.Documents;
using Microsoft.AspNetCore.Mvc;

namespace InWiki.Api.Endpoints;

public sealed record UploadResult(int Uploaded, List<string> Errors);

/// <summary>Who can use a document: "Everyone", "Managers" (Editors and Admins) or "Person" with a person's id.</summary>
public sealed record DocumentAccessRequest(string? Visibility, Guid? PersonId);

public static class DocumentEndpoints
{
    public static void MapDocumentEndpoints(this IEndpointRouteBuilder app)
    {
        // Only editors and admins can see, upload or open documents. Members only ask questions.
        var group = app.MapGroup("/api/documents").WithTags("Documents").RequireAuthorization(Policies.ManageDocuments);

        group.MapGet("/", (ISender sender, CancellationToken ct) => sender.QueryAsync(new ListDocumentsQuery(), ct));

        // The people a personal document can be for.
        group.MapGet("/people", (ISender sender, CancellationToken ct) => sender.QueryAsync(new ListPeopleQuery(), ct));

        // One command per file, so one bad file doesn't stop the others. Every file in one upload gets
        // the same "who can use it" setting, which must be given: nothing is shared by default.
        group.MapPost("/", async (
            IFormFileCollection files,
            [FromForm] string? visibility,
            [FromForm] Guid? personId,
            ISender sender,
            ILogger<UploadResult> logger,
            CancellationToken ct) =>
        {
            if (ParseAccess(visibility, personId) is not { } access)
                return Results.Problem(statusCode: StatusCodes.Status400BadRequest, title: "Invalid request",
                    detail: "Choose who can use these documents.");

            var errors = new List<string>();
            var uploaded = 0;
            foreach (var file in files)
            {
                try
                {
                    await using var stream = file.OpenReadStream();
                    var result = await sender.SendAsync(new UploadDocumentCommand(file.FileName, file.Length, stream, access), ct);
                    if (result.IsSuccess) uploaded++;
                    else errors.Add(result.Error!.Message);
                }
                catch (Exception ex) when (ex is not OperationCanceledException)
                {
                    logger.LogError(ex, "Upload failed for {File}", file.FileName);
                    errors.Add($"Couldn't upload {file.FileName}. Please try again.");
                }
            }

            return Results.Ok(new UploadResult(uploaded, errors));
        })
        // This API uses no cookies, so there is nothing for antiforgery to protect.
        .DisableAntiforgery();

        group.MapPut("/{id:guid}/access", async (Guid id, DocumentAccessRequest request, ISender sender, CancellationToken ct) =>
            ParseAccess(request.Visibility, request.PersonId) is { } access
                ? (await sender.SendAsync(new ChangeDocumentAccessCommand(id, access), ct)).Match(Results.NoContent)
                : Results.Problem(statusCode: StatusCodes.Status400BadRequest, title: "Invalid request",
                    detail: "Choose who can use this document."));

        group.MapPost("/{id:guid}/retry", async (Guid id, ISender sender, CancellationToken ct) =>
            (await sender.SendAsync(new RetryDocumentCommand(id), ct)).Match(Results.NoContent));

        group.MapDelete("/{id:guid}", async (Guid id, ISender sender, CancellationToken ct) =>
            (await sender.SendAsync(new DeleteDocumentCommand(id), ct)).Match(Results.NoContent));

        // Opens the original uploaded file, so users can check a source themselves.
        group.MapGet("/{id:guid}/file", async (Guid id, ISender sender, CancellationToken ct) =>
            (await sender.QueryAsync(new GetDocumentFileQuery(id), ct))
                .Match(file => Results.File(file.Path, file.ContentType, enableRangeProcessing: true)));
    }

    private static DocumentAccess? ParseAccess(string? visibility, Guid? personId) =>
        Enum.TryParse<DocumentVisibility>(visibility, ignoreCase: true, out var v) && Enum.IsDefined(v) && !int.TryParse(visibility, out _)
            ? new DocumentAccess(v, personId)
            : null;
}
