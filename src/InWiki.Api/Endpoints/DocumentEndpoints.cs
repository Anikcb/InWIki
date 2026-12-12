using InWiki.Application.Documents.Commands;
using InWiki.Application.Documents.Queries;
using InWiki.Application.Messaging;

namespace InWiki.Api.Endpoints;

public sealed record UploadResult(int Uploaded, List<string> Errors);

public static class DocumentEndpoints
{
    public static void MapDocumentEndpoints(this IEndpointRouteBuilder app)
    {
        // Only editors and admins can see, upload or open documents. Members only ask questions.
        var group = app.MapGroup("/api/documents").WithTags("Documents").RequireAuthorization(Policies.ManageDocuments);

        group.MapGet("/", (ISender sender, CancellationToken ct) => sender.QueryAsync(new ListDocumentsQuery(), ct));

        // One command per file, so one bad file doesn't stop the others.
        group.MapPost("/", async (IFormFileCollection files, ISender sender, ILogger<UploadResult> logger, CancellationToken ct) =>
        {
            var errors = new List<string>();
            var uploaded = 0;
            foreach (var file in files)
            {
                try
                {
                    await using var stream = file.OpenReadStream();
                    var result = await sender.SendAsync(new UploadDocumentCommand(file.FileName, file.Length, stream), ct);
                    if (result.IsSuccess) uploaded++;
                    else errors.Add(result.Error!.Message);
                }
                catch (Exception ex) when (ex is not OperationCanceledException)
                {
                    logger.LogError(ex, "Upload failed for {File}", file.FileName);
                    errors.Add($"Couldn't upload {file.FileName}. Please try again.");
                }
            }

            return new UploadResult(uploaded, errors);
        })
        // This API uses no cookies, so there is nothing for antiforgery to protect.
        .DisableAntiforgery();

        group.MapPost("/{id:guid}/retry", async (Guid id, ISender sender, CancellationToken ct) =>
            (await sender.SendAsync(new RetryDocumentCommand(id), ct)).Match(Results.NoContent));

        group.MapDelete("/{id:guid}", async (Guid id, ISender sender, CancellationToken ct) =>
            (await sender.SendAsync(new DeleteDocumentCommand(id), ct)).Match(Results.NoContent));

        // Opens the original uploaded file, so users can check a source themselves.
        group.MapGet("/{id:guid}/file", async (Guid id, ISender sender, CancellationToken ct) =>
            (await sender.QueryAsync(new GetDocumentFileQuery(id), ct))
                .Match(file => Results.File(file.Path, file.ContentType, enableRangeProcessing: true)));
    }
}
