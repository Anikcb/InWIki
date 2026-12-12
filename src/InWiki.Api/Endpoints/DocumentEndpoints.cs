using InWiki.Api.Services;
using InWiki.Core.Documents;

namespace InWiki.Api.Endpoints;

public sealed record DocumentDto(
    Guid Id,
    string FileName,
    string Status,
    int ChunkCount,
    long SizeBytes,
    string? Error,
    DateTime UploadedAt)
{
    public static DocumentDto From(Document d) => new(
        d.Id,
        d.FileName,
        d.Status.ToString(),
        d.ChunkCount,
        d.SizeBytes,
        d.Error,
        // SQLite returns dates without a kind; mark them UTC so JSON ends with "Z"
        // and the browser converts them to the user's local time.
        DateTime.SpecifyKind(d.UploadedAt, DateTimeKind.Utc));
}

public sealed record UploadResult(int Uploaded, List<string> Errors);

public static class DocumentEndpoints
{
    public static void MapDocumentEndpoints(this IEndpointRouteBuilder app)
    {
        // Only editors and admins can see, upload or open documents. Members only ask questions.
        var group = app.MapGroup("/api/documents").WithTags("Documents").RequireAuthorization(Policies.ManageDocuments);

        group.MapGet("/", async (DocumentService documents, CancellationToken ct) =>
            (await documents.ListAsync(ct)).Select(DocumentDto.From));

        group.MapPost("/", async (IFormFileCollection files, DocumentService documents, ILogger<DocumentService> logger, CancellationToken ct) =>
        {
            var errors = new List<string>();
            var uploaded = 0;
            foreach (var file in files)
            {
                if (file.Length > documents.MaxUploadBytes)
                {
                    errors.Add($"{file.FileName} is larger than {documents.MaxUploadBytes / 1024 / 1024} MB.");
                    continue;
                }

                try
                {
                    await using var stream = file.OpenReadStream();
                    await documents.UploadAsync(file.FileName, file.Length, stream, ct);
                    uploaded++;
                }
                catch (InvalidOperationException ex)
                {
                    errors.Add(ex.Message);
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

        group.MapPost("/{id:guid}/retry", async (Guid id, DocumentService documents, CancellationToken ct) =>
        {
            await documents.RetryAsync(id, ct);
            return Results.NoContent();
        });

        group.MapDelete("/{id:guid}", async (Guid id, DocumentService documents, CancellationToken ct) =>
        {
            await documents.DeleteAsync(id, ct);
            return Results.NoContent();
        });

        // Opens the original uploaded file, so users can check a source themselves.
        group.MapGet("/{id:guid}/file", async (Guid id, DocumentService documents, DocumentStorage storage, CancellationToken ct) =>
        {
            var document = await documents.FindAsync(id, ct);
            return document is null
                ? Results.NotFound()
                : Results.File(storage.GetPath(document.StoredFileName), document.ContentType, enableRangeProcessing: true);
        });
    }
}
