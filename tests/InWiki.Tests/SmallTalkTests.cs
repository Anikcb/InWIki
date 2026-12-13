using InWiki.Core.Chat;

namespace InWiki.Tests;

public class SmallTalkTests
{
    [Theory]
    [InlineData("hi")]
    [InlineData("Hello!")]
    [InlineData("hey there")]
    [InlineData("Heyyy")]
    [InlineData("hi InWiki 👋")]
    [InlineData("hello, how are you?")]
    [InlineData("Good morning")]
    [InlineData("good evening everyone")]
    public void Greetings_get_a_greeting(string message)
    {
        var reply = SmallTalk.Reply(message, "Anik");

        Assert.NotNull(reply);
        Assert.Contains("Anik", reply);
        Assert.Contains("documents", reply);
    }

    [Fact]
    public void Good_morning_is_answered_in_kind()
    {
        Assert.StartsWith("Good morning, Anik!", SmallTalk.Reply("good morning!", "Anik"));
        Assert.StartsWith("Hello!", SmallTalk.Reply("hi"));
    }

    [Theory]
    [InlineData("What can you do?")]
    [InlineData("what can you help me with")]
    [InlineData("who are you")]
    [InlineData("What is InWiki?")]
    [InlineData("how does this work?")]
    [InlineData("help")]
    [InlineData("What can I ask?")]
    public void Questions_about_InWiki_explain_it(string message)
    {
        Assert.Equal(SmallTalk.AboutInWiki(), SmallTalk.Reply(message));
    }

    [Fact]
    public void People_who_do_not_see_sources_are_not_told_about_them()
    {
        Assert.Contains("sources", SmallTalk.Reply("what can you do?", showSources: true));
        Assert.DoesNotContain("sources", SmallTalk.Reply("what can you do?", showSources: false));
        Assert.DoesNotContain("passage", SmallTalk.Reply("hi, who are you?", "Anik", showSources: false));
    }

    [Fact]
    public void A_greeting_with_a_question_about_InWiki_gets_both()
    {
        var reply = SmallTalk.Reply("Hi, what can you do?", "Anik");

        Assert.StartsWith("Hello, Anik!", reply);
        Assert.Contains(SmallTalk.AboutInWiki(), reply);
    }

    [Theory]
    [InlineData("thanks")]
    [InlineData("Thank you so much!")]
    [InlineData("bye")]
    [InlineData("good night")]
    public void Thanks_and_goodbyes_get_a_short_reply(string message)
    {
        Assert.NotNull(SmallTalk.Reply(message));
    }

    [Theory]
    [InlineData("Where do employees park?")]
    [InlineData("hi, where do I park?")]
    [InlineData("Good morning, how many sick days do we get?")]
    [InlineData("What can you tell me about the leave policy?")]
    [InlineData("help with expense claims")]
    [InlineData("history of the company")]
    [InlineData("Hiring process")]
    [InlineData("thanks giving holiday dates")]
    [InlineData("")]
    public void Real_questions_go_to_the_documents(string message)
    {
        Assert.Null(SmallTalk.Reply(message));
    }

    [Fact]
    public void Small_talk_is_left_out_of_the_search()
    {
        ChatTurn[] history = [new(true, "Where do employees park?"), new(false, "Garage B [1]."), new(true, "hi"), new(false, "Hello!")];

        Assert.Equal("Where do employees park?\nand visitors?", PromptBuilder.BuildSearchQuery("and visitors?", history));
    }
}
