using System.Text;
using System.Text.RegularExpressions;

namespace InWiki.Core.Chat;

/// <summary>
/// Takes the citation numbers like [1] or [1, 2] out of an answer, for people who see only the answer
/// and not its sources. "Garage B on level 3 [1]." becomes "Garage B on level 3."
/// </summary>
public static partial class Citations
{
    public static string Remove(string text) => Citation().Replace(text, "");

    // The space before a citation goes too, so no gap is left before the full stop.
    [GeneratedRegex(@"[ \t]*\[\d+(?:\s*,\s*\d+)*\]")]
    internal static partial Regex Citation();

    /// <summary>
    /// Removes citations from an answer that arrives in pieces. A citation can be split across pieces
    /// ("[" then "1]"), so text that could still become one is held back until the next piece shows what it is.
    /// </summary>
    public sealed class StreamFilter
    {
        // Longer than any real citation: a "[" this far back is ordinary text.
        private const int MaxHeld = 24;
        private readonly StringBuilder held = new();

        /// <summary>Adds a piece and returns the text that is safe to show now (maybe empty).</summary>
        public string Push(string piece)
        {
            held.Append(piece);
            var text = Remove(held.ToString());

            var keepFrom = HoldFrom(text);
            held.Clear().Append(text, keepFrom, text.Length - keepFrom);
            return text[..keepFrom];
        }

        /// <summary>Returns whatever is still held, at the end of the answer.</summary>
        public string Flush()
        {
            var rest = Remove(held.ToString());
            held.Clear();
            return rest;
        }

        /// <summary>Where the text that might still be (the start of) a citation begins.</summary>
        private static int HoldFrom(string text)
        {
            var end = text.Length;
            var open = text.LastIndexOf('[');
            if (open >= 0 && text.IndexOf(']', open) < 0 && end - open <= MaxHeld && IsCitationStart(text.AsSpan(open + 1)))
            {
                end = open;
            }

            // Spaces just before a possible citation, or at the very end, wait too: they go if a citation follows.
            while (end > 0 && text[end - 1] is ' ' or '\t') end--;
            return end;
        }

        private static bool IsCitationStart(ReadOnlySpan<char> afterBracket)
        {
            foreach (var c in afterBracket)
            {
                if (!char.IsDigit(c) && c is not (',' or ' ')) return false;
            }
            return true;
        }
    }
}
