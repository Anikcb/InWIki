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
            var position = 0;
            foreach (Match match in Token().Matches(lines[l]))
            {
                if (match.Index > position)
                {
                    segments.Add(new AnswerSegment(SegmentKind.Text, lines[l][position..match.Index]));
                }

                if (match.Groups["bold"].Success)
                {
                    segments.Add(new AnswerSegment(SegmentKind.Bold, match.Groups["bold"].Value));
                }
                else
                {
                    // "[1, 3]" cites two sources. Numbers with no matching source stay as text.
                    foreach (var number in ParseNumbers(match.Groups["cite"].Value))
                    {
                        segments.Add(number >= 1 && number <= sourceCount
                            ? new AnswerSegment(SegmentKind.Citation, number.ToString(), number)
                            : new AnswerSegment(SegmentKind.Text, $"[{number}]"));
                    }
                }

                position = match.Index + match.Length;
            }

            if (position < lines[l].Length)
            {
                segments.Add(new AnswerSegment(SegmentKind.Text, lines[l][position..]));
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
}
