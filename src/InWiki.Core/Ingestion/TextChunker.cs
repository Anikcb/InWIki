using System.Text;
using System.Text.RegularExpressions;

namespace InWiki.Core.Ingestion;

/// <summary>A piece of a document small enough to embed and to send to the model.</summary>
public sealed record TextChunk(int Index, int? Page, string Text);

/// <summary>
/// Splits text into overlapping chunks of roughly <c>chunkSize</c> characters.
/// Chunks never cross a page boundary, so every chunk can cite one page,
/// and they break between words, so no word is cut in half.
/// </summary>
public static partial class TextChunker
{
    public static List<TextChunk> Chunk(IEnumerable<PageText> pages, int chunkSize, int overlap)
    {
        ArgumentOutOfRangeException.ThrowIfLessThan(chunkSize, 100);
        ArgumentOutOfRangeException.ThrowIfNegative(overlap);
        if (overlap >= chunkSize)
        {
            throw new ArgumentException("Overlap must be smaller than the chunk size.", nameof(overlap));
        }

        var chunks = new List<TextChunk>();
        foreach (var page in pages)
        {
            var words = Whitespace().Split(page.Text.Trim()).Where(w => w.Length > 0).ToArray();
            var start = 0;
            while (start < words.Length)
            {
                var builder = new StringBuilder();
                var end = start;
                while (end < words.Length && (builder.Length == 0 || builder.Length + 1 + words[end].Length <= chunkSize))
                {
                    if (builder.Length > 0) builder.Append(' ');
                    builder.Append(words[end]);
                    end++;
                }

                chunks.Add(new TextChunk(chunks.Count, page.Page, builder.ToString()));
                if (end >= words.Length) break;

                // Step back far enough to repeat about `overlap` characters in the next chunk.
                var next = end;
                var repeated = 0;
                while (next > start + 1 && repeated + words[next - 1].Length + 1 <= overlap)
                {
                    next--;
                    repeated += words[next].Length + 1;
                }

                start = next;
            }
        }

        return chunks;
    }

    [GeneratedRegex(@"\s+")]
    private static partial Regex Whitespace();
}
