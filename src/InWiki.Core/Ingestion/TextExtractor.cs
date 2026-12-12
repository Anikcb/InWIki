using UglyToad.PdfPig;
using UglyToad.PdfPig.DocumentLayoutAnalysis.TextExtractor;

namespace InWiki.Core.Ingestion;

/// <summary>Text from one page of a document. Page is null for files without pages.</summary>
public sealed record PageText(int? Page, string Text);

public static class TextExtractor
{
    public static async Task<IReadOnlyList<PageText>> ExtractAsync(string path, CancellationToken ct)
    {
        var extension = Path.GetExtension(path).ToLowerInvariant();
        return extension switch
        {
            ".pdf" => ExtractPdf(path),
            ".txt" or ".md" => [new PageText(null, await File.ReadAllTextAsync(path, ct))],
            _ => throw new NotSupportedException($"Files of type {extension} are not supported."),
        };
    }

    private static List<PageText> ExtractPdf(string path)
    {
        using var pdf = PdfDocument.Open(path);
        var pages = new List<PageText>();
        foreach (var page in pdf.GetPages())
        {
            var text = ContentOrderTextExtractor.GetText(page);
            if (!string.IsNullOrWhiteSpace(text))
            {
                pages.Add(new PageText(page.Number, text));
            }
        }

        if (pages.Count == 0)
        {
            throw new InvalidOperationException(
                "No text found in this PDF. Scanned PDFs need OCR, which InWiki does not do yet.");
        }

        return pages;
    }
}
