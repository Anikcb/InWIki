using Microsoft.Extensions.Options;

namespace InWiki.Core.Documents;

/// <summary>Saves uploaded files to disk under the data folder.</summary>
public sealed class DocumentStorage
{
    public static readonly IReadOnlyDictionary<string, string> SupportedTypes =
        new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
        {
            [".pdf"] = "application/pdf",
            [".txt"] = "text/plain",
            [".md"] = "text/markdown",
        };

    private readonly string _folder;

    public DocumentStorage(IOptions<InWikiOptions> options)
    {
        _folder = Path.GetFullPath(Path.Combine(options.Value.DataPath, "uploads"));
        Directory.CreateDirectory(_folder);
    }

    public static bool IsSupported(string fileName) =>
        SupportedTypes.ContainsKey(Path.GetExtension(fileName));

    public async Task<string> SaveAsync(Guid documentId, string fileName, Stream content, CancellationToken ct)
    {
        // Never trust the uploaded name for the path: store as <id><ext>.
        var storedName = documentId.ToString("N") + Path.GetExtension(fileName).ToLowerInvariant();
        await using var file = File.Create(GetPath(storedName));
        await content.CopyToAsync(file, ct);
        return storedName;
    }

    public string GetPath(string storedFileName) =>
        Path.Combine(_folder, Path.GetFileName(storedFileName));

    public void Delete(string storedFileName)
    {
        var path = GetPath(storedFileName);
        if (File.Exists(path))
        {
            File.Delete(path);
        }
    }
}
