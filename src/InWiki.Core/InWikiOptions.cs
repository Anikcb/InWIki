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

    /// <summary>The reply when nothing in the documents is close to the question, like "write me a poem".</summary>
    public string OffTopicAnswer { get; set; } = DefaultOffTopicAnswer;

    /// <summary>
    /// The reply when the question is close to the documents but they don't answer it, like
    /// "how much maternity leave do we get?" when no document covers maternity leave.
    /// </summary>
    public string NotInDocumentsAnswer { get; set; } = DefaultNotInDocumentsAnswer;

    public const string DefaultOffTopicAnswer =
        "This question doesn't seem to be related to HR. Please ask something HR can answer, " +
        "such as leave, benefits, working hours or company policies.";

    public const string DefaultNotInDocumentsAnswer =
        "I couldn't find the answer to that in the HR documents. Please contact HR directly for help with this.";

    /// <summary>
    /// How many questions one person may ask a minute (greetings don't count), so nobody can flood
    /// the AI model everyone shares. 0 turns the limit off. Each person also gets one answer at a time.
    /// </summary>
    public int ChatLimitPerMinute { get; set; } = 10;

    public long MaxUploadBytes { get; set; } = 20 * 1024 * 1024;

    /// <summary>
    /// Secret for signing sign-in tokens, at least 32 characters. Leave empty to have one
    /// generated and kept in the data folder (jwt.key).
    /// </summary>
    public string JwtKey { get; set; } = "";

    /// <summary>
    /// One-time code needed to create the first admin. Leave empty to have a random code
    /// generated and printed in the server log on first start.
    /// </summary>
    public string SetupCode { get; set; } = "";

    /// <summary>How long a sign-in lasts before the user must sign in again.</summary>
    public int TokenLifetimeHours { get; set; } = 8;

    /// <summary>
    /// The address people use to open InWiki, like https://wiki.example.com. Links in emails
    /// (invitations, password resets) point here. It is never taken from the request, because a
    /// forged Host header could otherwise send reset links to another site.
    /// </summary>
    public string PublicUrl { get; set; } = "http://localhost:8080";

    /// <summary>Mail server for invitations and password resets. Email is off while Host is empty.</summary>
    public SmtpOptions Smtp { get; set; } = new();
}

public sealed class SmtpOptions
{
    public string Host { get; set; } = "";
    public int Port { get; set; } = 587;
    public string Username { get; set; } = "";
    public string Password { get; set; } = "";

    /// <summary>The sender, like "InWiki &lt;inwiki@example.com&gt;". Defaults to Username.</summary>
    public string From { get; set; } = "";

    /// <summary>Auto, StartTls, SslOnConnect or None. Auto picks what the port usually uses.</summary>
    public string Security { get; set; } = "Auto";
}
