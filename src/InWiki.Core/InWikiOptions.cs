namespace InWiki.Core;

/// <summary>Settings for InWiki, bound from the "InWiki" config section.</summary>
public sealed class InWikiOptions
{
    public const string SectionName = "InWiki";

    public string OllamaUrl { get; set; } = "http://localhost:11434";
    public string ChatModel { get; set; } = "llama3.2";
    public string EmbeddingModel { get; set; } = "nomic-embed-text";

    public string QdrantHost { get; set; } = "localhost";
    public int QdrantPort { get; set; } = 6334;
    public string CollectionName { get; set; } = "inwiki_chunks";

    /// <summary>Folder for uploaded files and the SQLite database.</summary>
    public string DataPath { get; set; } = "data";

    public int ChunkSize { get; set; } = 1000;
    public int ChunkOverlap { get; set; } = 200;

    /// <summary>How many chunks to send to the model with each question.</summary>
    public int TopK { get; set; } = 5;

    /// <summary>Chunks less similar than this are ignored (cosine similarity, 0 to 1).</summary>
    public float MinScore { get; set; } = 0.5f;

    public long MaxUploadBytes { get; set; } = 20 * 1024 * 1024;
}
