using InWiki.Core.Chat;
using InWiki.Core.Retrieval;
using Microsoft.Extensions.AI;

namespace InWiki.Tests;

public class PromptBuilderTests
{
    private static Source MakeSource(int number, int? page) =>
        new(number, new RetrievedChunk(Guid.NewGuid(), "Handbook.pdf", page, 3, $"Chunk text {number}", 0.8f));

    [Fact]
    public void Numbers_sources_and_ends_with_the_question()
    {
        var messages = PromptBuilder.Build("How many days?", [MakeSource(1, 14), MakeSource(2, null)], []);

        Assert.Equal(ChatRole.System, messages[0].Role);
        var prompt = messages[^1].Text;
        Assert.Contains("[1] Handbook.pdf, page 14\nChunk text 1", prompt);
        Assert.Contains("[2] Handbook.pdf, part 4\nChunk text 2", prompt);
        Assert.Contains("Question: How many days?", prompt);
        Assert.EndsWith(PromptBuilder.CitationReminder, prompt);
    }

    [Fact]
    public void Includes_only_recent_history()
    {
        var history = Enumerable.Range(0, 10).Select(i => new ChatTurn(i % 2 == 0, $"turn {i}")).ToList();

        var messages = PromptBuilder.Build("Next?", [], history);

        Assert.Equal(1 + PromptBuilder.HistoryTurns + 1, messages.Count);
        Assert.Equal("turn 4", messages[1].Text);
    }

    [Fact]
    public void Search_query_adds_the_previous_question()
    {
        var history = new List<ChatTurn> { new(true, "What is the leave policy?"), new(false, "18 days [1].") };

        Assert.Equal("What is the leave policy?\nAnd for part-time staff?",
            PromptBuilder.BuildSearchQuery("And for part-time staff?", history));
        Assert.Equal("Hello?", PromptBuilder.BuildSearchQuery("Hello?", []));
    }
}
