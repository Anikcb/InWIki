using InWiki.Core.Ingestion;

namespace InWiki.Tests;

public class TextChunkerTests
{
    private static string Words(int count) =>
        string.Join(' ', Enumerable.Range(1, count).Select(i => $"word{i}"));

    [Fact]
    public void Short_text_becomes_one_chunk()
    {
        var chunks = TextChunker.Chunk([new PageText(1, "Hello   world.\n\nSecond line.")], 500, 50);

        var chunk = Assert.Single(chunks);
        Assert.Equal("Hello world. Second line.", chunk.Text);
        Assert.Equal(1, chunk.Page);
    }

    [Fact]
    public void Chunks_stay_within_size_and_keep_whole_words()
    {
        var chunks = TextChunker.Chunk([new PageText(null, Words(500))], 200, 40);

        Assert.True(chunks.Count > 1);
        Assert.All(chunks, c => Assert.True(c.Text.Length <= 200));
        Assert.All(chunks, c => Assert.All(c.Text.Split(' '), w => Assert.StartsWith("word", w)));
    }

    [Fact]
    public void Consecutive_chunks_overlap()
    {
        var chunks = TextChunker.Chunk([new PageText(null, Words(300))], 200, 40);

        for (var i = 1; i < chunks.Count; i++)
        {
            var previousLastWord = chunks[i - 1].Text.Split(' ')[^1];
            Assert.Contains(previousLastWord, chunks[i].Text.Split(' '));
        }
    }

    [Fact]
    public void All_words_are_kept()
    {
        var chunks = TextChunker.Chunk([new PageText(null, Words(300))], 200, 40);

        var seen = chunks.SelectMany(c => c.Text.Split(' ')).ToHashSet();
        Assert.Equal(300, seen.Count);
    }

    [Fact]
    public void Chunks_do_not_cross_pages_and_are_numbered_in_order()
    {
        var chunks = TextChunker.Chunk([new PageText(1, Words(100)), new PageText(2, "Page two text.")], 300, 50);

        Assert.Equal(2, chunks[^1].Page);
        Assert.Equal("Page two text.", chunks[^1].Text);
        Assert.Equal(Enumerable.Range(0, chunks.Count), chunks.Select(c => c.Index));
    }

    [Fact]
    public void Overlap_must_be_smaller_than_chunk_size()
    {
        Assert.Throws<ArgumentException>(() => TextChunker.Chunk([new PageText(null, "x")], 200, 200));
    }
}
