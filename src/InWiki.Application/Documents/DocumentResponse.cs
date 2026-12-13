using InWiki.Core.Documents;

namespace InWiki.Application.Documents;

/// <summary>A document as the Documents page shows it, with who can get answers from it.</summary>
public sealed record DocumentResponse(
    Guid Id,
    string FileName,
    string Status,
    int ChunkCount,
    long SizeBytes,
    string? Error,
    DateTime UploadedAt,
    string Visibility,
    Guid? PersonId,
    string? PersonName)
{
    public static DocumentResponse Create(
        Guid id, string fileName, DocumentStatus status, int chunkCount, long sizeBytes, string? error, DateTime uploadedAt,
        DocumentVisibility visibility, Guid? personId, string? personName) =>
        // SQLite returns dates without a kind; mark them UTC so JSON ends with "Z"
        // and the browser converts them to the user's local time.
        new(id, fileName, status.ToString(), chunkCount, sizeBytes, error, DateTime.SpecifyKind(uploadedAt, DateTimeKind.Utc),
            visibility.ToString(), personId, personName);
}

/// <summary>Someone a personal document can be for.</summary>
public sealed record PersonResponse(Guid Id, string Name, string Email, string? JobTitle);
