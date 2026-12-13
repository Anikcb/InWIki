using System.Text;
using System.Text.RegularExpressions;

namespace InWiki.Core.Chat;

/// <summary>
/// Replies to greetings, thanks, goodbyes and questions about InWiki itself ("what can you do?").
/// These aren't about the documents, so searching for them would only find nothing and answer
/// "I couldn't find anything". The replies are fixed: instant, free, and never made up by the model.
/// Only a whole message counts: "hi, where do I park?" is still a question for the documents.
/// </summary>
public static partial class SmallTalk
{
    private const string AboutStart =
        """
        I'm InWiki, your company's knowledge assistant. I answer questions from the documents your team has uploaded, such as handbooks, policies and guides.

        - Ask in plain language, for example "How many sick days do we get?" or "How do I book a meeting room?"

        """;

    private const string AboutSources =
        "- Every answer shows small numbers for its sources. Click one to see the exact passage, file and page.\n";

    private const string AboutEnd =
        """
        - Ask follow-up questions, like "and for part-time staff?"
        - If the documents don't cover something, I'll say so instead of guessing.

        Start a new chat for a new topic. Your chats are saved, and only you can see them.
        """;

    /// <summary>What InWiki tells people about itself. Only people who see sources hear about them.</summary>
    public static string AboutInWiki(bool showSources = true) => AboutStart + (showSources ? AboutSources : "") + AboutEnd;

    /// <summary>The reply for a small-talk message, or null if it is a real question.</summary>
    /// <param name="firstName">Used in greetings when known.</param>
    /// <param name="showSources">Whether the asker sees sources (Editors and Admins).</param>
    public static string? Reply(string message, string? firstName = null, bool showSources = true)
    {
        var text = Normalize(message);
        if (text.Length == 0 || text.Length > 80) return null;
        bool Is(Regex rule) => rule.IsMatch(text) || rule.IsMatch(WithoutFiller(text));

        // A greeting may come first: "hi, what can you do?"
        string? greeting = null;
        var match = GreetingStart().Match(text);
        if (match.Success)
        {
            greeting = match.Groups["greeting"].Value;
            text = text[match.Length..].Trim();
        }

        var hello = greeting is null ? null : Greet(greeting, firstName);

        if (WithoutFiller(text).Length == 0 || Is(HowAreYou()))
        {
            if (hello is null && !Is(HowAreYou())) return null;
            var howAreYou = Is(HowAreYou()) ? " I'm doing well, thanks for asking." : "";
            return $"{hello ?? Greet("hello", firstName)}{howAreYou} What would you like to know from your company's documents?" +
                   " You can also ask me what I can do.";
        }

        if (Is(AboutMe())) return hello is null ? AboutInWiki(showSources) : $"{hello} {AboutInWiki(showSources)}";

        if (greeting is not null) return null; // "hi, where do I park?": a real question after a greeting.

        if (Is(Thanks())) return "You're welcome! Ask me anything else about your documents whenever you need.";
        if (Is(Goodbye())) return "Goodbye! Your chat is saved, so you can come back to it any time.";
        return null;
    }

    public static bool IsSmallTalk(string message) => Reply(message) is not null;

    private static string Greet(string greeting, string? firstName)
    {
        var name = string.IsNullOrWhiteSpace(firstName) ? "" : $", {firstName.Trim()}";
        var words = greeting.StartsWith("good ") ? $"Good {greeting[5..]}" : "Hello";
        return $"{words}{name}!";
    }

    /// <summary>Lower case, letters and digits only, single spaces.</summary>
    private static string Normalize(string message)
    {
        var builder = new StringBuilder(message.Length);
        foreach (var c in message.ToLowerInvariant().Replace('’', '\''))
        {
            builder.Append(char.IsLetterOrDigit(c) || c == '\'' ? c : ' ');
        }

        return Spaces().Replace(builder.ToString(), " ").Trim();
    }

    /// <summary>Without polite filler at the end: "thanks team" is "thanks".</summary>
    private static string WithoutFiller(string text) => Filler().Replace(text, "").Trim();

    [GeneratedRegex(@"\s+")]
    private static partial Regex Spaces();

    // "hello there", "hi inwiki", "thanks a lot": the extra words don't change the meaning.
    [GeneratedRegex(@"(\s+(there|inwiki|bot|team|friend|buddy|please|pls))+$")]
    private static partial Regex Filler();

    [GeneratedRegex(@"^(?<greeting>h+i+|h+e+l+o+|hey+|hiya|howdy|yo|greetings|hola|namaste|assalamu? ?alaikum|salam|good (morning|afternoon|evening|day))\b(\s+(there|inwiki|bot|team|everyone|all))*")]
    private static partial Regex GreetingStart();

    [GeneratedRegex(@"^(how are you( doing)?( today)?|how's it going|how is it going|what's up|whats up|sup)$")]
    private static partial Regex HowAreYou();

    [GeneratedRegex(@"^((so |and )?(what|which) (things |questions )?(can|do|could) (you|i|inwiki) (do|help( me)?( with)?|ask( you)?|answer)( for me)?|what do you do|who are you|what are you|what is inwiki|what's inwiki|whats inwiki|what is this|what's this|how does (this|it|inwiki) work|how do (i|you) use (this|you|it|inwiki)|how can you help( me)?|what can i ask|help|help me|i need help|can you help( me)?|tell me about (yourself|you|inwiki)|introduce yourself)$")]
    private static partial Regex AboutMe();

    [GeneratedRegex(@"^(thanks?( you)?( so much| a lot| very much)?|thank u|thx|ty|cheers|great( thanks)?|ok(ay)? thanks?|perfect( thanks)?|awesome( thanks)?|nice|cool)$")]
    private static partial Regex Thanks();

    [GeneratedRegex(@"^(bye|goodbye|good bye|see you|see ya|good night|goodnight|cya|later|that's all|thats all)$")]
    private static partial Regex Goodbye();
}
