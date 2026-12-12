using System.Text.RegularExpressions;

namespace InWiki.Core.Chat;

public enum SegmentKind
{
    Text,
    Bold,
    Citation,
    LineBreak
}

/// <summary>A piece of an answer: plain text, bold text, a citation like [2], or a line break.</summary>
public sealed record AnswerSegment(SegmentKind Kind, string Text, int CitationNumber = 0);

/// <summary>Splits a model answer into segments the UI can render, and finds which sources it cited.</summary>
public static partial class AnswerParser
{
    public static List<AnswerSegment> Parse(string answer, int sourceCount)
    {
        var segments = new List<AnswerSegment>();
        var lines = answer.Replace("\r\n", "\n").Split('\n');
        for (var l = 0; l < lines.Length; l++)
        {
            if (l > 0) segments.Add(new AnswerSegment(SegmentKind.LineBreak, ""));
            // Show markdown list items ("* item" or "- item") as bullets.
            var line = ListMarker().Replace(lines[l], "• ");
            var position = 0;
            foreach (Match match in Token().Matches(line))
            {
                if (match.Index > position)
                {
                    segments.Add(new AnswerSegment(SegmentKind.Text, line[position..match.Index]));
                }

                if (match.Groups["bold"].Success)
                {
                    segments.Add(new AnswerSegment(SegmentKind.Bold, match.Groups["bold"].Value));
                }
                else
                {
                    // "[1, 3]" cites two sources. Small models sometimes cite a source that
                    // doesn't exist, like [7] of 5; those are dropped rather than shown as dead links.
                    foreach (var number in ParseNumbers(match.Groups["cite"].Value).Where(n => n >= 1 && n <= sourceCount))
                    {
                        segments.Add(new AnswerSegment(SegmentKind.Citation, number.ToString(), number));
                    }
                }

                position = match.Index + match.Length;
            }

            if (position < line.Length)
            {
                segments.Add(new AnswerSegment(SegmentKind.Text, line[position..]));
            }
        }

        return segments;
    }

    public static IReadOnlyList<int> CitedNumbers(string answer, int sourceCount) =>
        Parse(answer, sourceCount)
            .Where(s => s.Kind == SegmentKind.Citation)
            .Select(s => s.CitationNumber)
            .Distinct()
            .Order()
            .ToList();

    private static IEnumerable<int> ParseNumbers(string list) =>
        list.Split(',', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries).Select(int.Parse);

    [GeneratedRegex(@"\*\*(?<bold>[^*]+)\*\*|\[(?<cite>\d+(?:\s*,\s*\d+)*)\]")]
    private static partial Regex Token();

    [GeneratedRegex(@"^\s*[*-]\s+")]
    private static partial Regex ListMarker();
}
