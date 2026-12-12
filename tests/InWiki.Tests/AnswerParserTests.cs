using InWiki.Core.Chat;

namespace InWiki.Tests;

public class AnswerParserTests
{
    [Fact]
    public void Finds_citations_and_text()
    {
        var segments = AnswerParser.Parse("You get 18 days [1]. Carry over 5 [2].", sourceCount: 2);

        Assert.Equal(
            [SegmentKind.Text, SegmentKind.Citation, SegmentKind.Text, SegmentKind.Citation, SegmentKind.Text],
            segments.Select(s => s.Kind));
        Assert.Equal(1, segments[1].CitationNumber);
        Assert.Equal(2, segments[3].CitationNumber);
    }

    [Fact]
    public void Splits_grouped_citations()
    {
        Assert.Equal([1, 3], AnswerParser.CitedNumbers("Both say so [3, 1].", sourceCount: 3));
    }

    [Fact]
    public void Ignores_numbers_without_a_source()
    {
        var segments = AnswerParser.Parse("See [7].", sourceCount: 2);

        Assert.DoesNotContain(segments, s => s.Kind == SegmentKind.Citation);
        Assert.Contains(segments, s => s.Text == "[7]");
    }

    [Fact]
    public void Handles_bold_and_line_breaks()
    {
        var segments = AnswerParser.Parse("**18 days** a year\nper employee", sourceCount: 0);

        Assert.Equal(SegmentKind.Bold, segments[0].Kind);
        Assert.Equal("18 days", segments[0].Text);
        Assert.Contains(segments, s => s.Kind == SegmentKind.LineBreak);
    }
}
