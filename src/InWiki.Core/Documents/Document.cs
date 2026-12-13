using InWiki.Core.Users;

namespace InWiki.Core.Documents;

public enum DocumentStatus
{
    Queued,
    Processing,
    Ready,
    Failed
}

/// <summary>An uploaded file and where it is in the ingestion pipeline.</summary>
public sealed class Document
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public required string FileName { get; set; }
    public required string StoredFileName { get; set; }
    public required string ContentType { get; set; }
    public long SizeBytes { get; set; }
    public DocumentStatus Status { get; set; } = DocumentStatus.Queued;
    public int ChunkCount { get; set; }
    public string? Error { get; set; }
    public DateTime UploadedAt { get; set; } = DateTime.UtcNow;
    public DateTime? ProcessedAt { get; set; }

    /// <summary>Who can get answers from it. Existing documents are for everyone.</summary>
    public DocumentVisibility Visibility { get; set; } = DocumentVisibility.Everyone;

    /// <summary>
    /// The one person a <see cref="DocumentVisibility.Person"/> document is for. Cleared if their account
    /// is removed, which leaves the document for nobody's questions (Editors and Admins still see it listed).
    /// </summary>
    public Guid? PersonId { get; set; }
    public User? Person { get; set; }
}
