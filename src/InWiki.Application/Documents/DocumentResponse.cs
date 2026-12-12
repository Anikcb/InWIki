using InWiki.Core.Documents;

namespace InWiki.Application.Documents;

/// <summary>A document as the Documents page shows it.</summary>
public sealed record DocumentResponse(
    Guid Id,
    string FileName,
    string Status,
    int ChunkCount,
    long SizeBytes,
    string? Error,
    DateTime UploadedAt)
{
    public static DocumentResponse Create(Guid id, string fileName, DocumentStatus status, int chunkCount, long sizeBytes, string? error, DateTime uploadedAt) =>
        // SQLite returns dates without a kind; mark them UTC so JSON ends with "Z"
        // and the browser converts them to the user's local time.
        new(id, fileName, status.ToString(), chunkCount, sizeBytes, error, DateTime.SpecifyKind(uploadedAt, DateTimeKind.Utc));
}
