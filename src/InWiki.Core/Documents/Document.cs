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
}
