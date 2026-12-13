using InWiki.Application.Chat;
using InWiki.Core;
using Microsoft.Extensions.Options;

namespace InWiki.Tests;

public class ChatLimiterTests
{
    private static ChatLimiter Limiter(int perMinute, TimeProvider? clock = null) =>
        new(Options.Create(new InWikiOptions { ChatLimitPerMinute = perMinute }), clock);

    private sealed class FakeClock : TimeProvider
    {
        public DateTimeOffset Now { get; set; } = new(2026, 12, 13, 9, 0, 0, TimeSpan.Zero);

        public override DateTimeOffset GetUtcNow() => Now;
    }

    /// <summary>Asks and lets the answer finish right away.</summary>
    private static ChatStart Ask(ChatLimiter limiter, Guid user, bool counts = true)
    {
        var start = limiter.TryStart(user, counts);
        start.Slot?.Dispose();
        return start;
    }

    [Fact]
    public void Allows_the_limit_then_refuses_with_a_wait()
    {
        var limiter = Limiter(3);
        var user = Guid.NewGuid();

        Assert.True(Ask(limiter, user).IsStarted);
        Assert.True(Ask(limiter, user).IsStarted);
        Assert.True(Ask(limiter, user).IsStarted);
        var refused = Ask(limiter, user);

        Assert.False(refused.IsStarted);
        Assert.Contains("up to 3 questions a minute", refused.RefusedMessage);
        Assert.NotNull(refused.RetryAfter);
        Assert.InRange(refused.RetryAfter!.Value.TotalSeconds, 1, 60);
    }

    [Fact]
    public void Says_how_many_questions_are_left()
    {
        var limiter = Limiter(3);
        var user = Guid.NewGuid();

        Assert.Equal(2, Ask(limiter, user).QuestionsLeft);
        Assert.Equal(1, Ask(limiter, user).QuestionsLeft);
        Assert.Null(Ask(limiter, user, counts: false).QuestionsLeft); // small talk doesn't count
        Assert.Equal(0, Ask(limiter, user).QuestionsLeft);
    }

    [Fact]
    public void Each_person_has_their_own_limit()
    {
        var limiter = Limiter(1);
        var rahim = Guid.NewGuid();
        var sara = Guid.NewGuid();

        Assert.True(Ask(limiter, rahim).IsStarted);
        Assert.False(Ask(limiter, rahim).IsStarted);
        Assert.True(Ask(limiter, sara).IsStarted);
    }

    [Fact]
    public void Small_talk_does_not_count()
    {
        var limiter = Limiter(1);
        var user = Guid.NewGuid();

        for (var i = 0; i < 5; i++) Assert.True(Ask(limiter, user, counts: false).IsStarted);
        Assert.True(Ask(limiter, user).IsStarted);
    }

    [Fact]
    public void One_answer_at_a_time()
    {
        var limiter = Limiter(10);
        var user = Guid.NewGuid();

        var first = limiter.TryStart(user, true);
        var second = limiter.TryStart(user, true);

        Assert.True(first.IsStarted);
        Assert.False(second.IsStarted);
        Assert.Contains("wait until the answer", second.RefusedMessage);
        Assert.Null(second.RetryAfter);

        first.Slot!.Dispose();
        first.Slot.Dispose(); // finishing twice is harmless
        Assert.True(Ask(limiter, user).IsStarted);
    }

    [Fact]
    public void Waiting_for_an_answer_does_not_use_up_the_limit()
    {
        var limiter = Limiter(2);
        var user = Guid.NewGuid();

        var answering = limiter.TryStart(user, true);
        for (var i = 0; i < 5; i++) Assert.False(limiter.TryStart(user, true).IsStarted);
        answering.Slot!.Dispose();

        Assert.True(Ask(limiter, user).IsStarted); // the refused tries above didn't count
    }

    [Fact]
    public void Zero_turns_the_per_minute_limit_off()
    {
        var limiter = Limiter(0);
        var user = Guid.NewGuid();

        for (var i = 0; i < 50; i++) Assert.True(Ask(limiter, user).IsStarted);
    }

    [Fact]
    public void The_wait_is_exactly_until_the_oldest_question_is_a_minute_old()
    {
        var clock = new FakeClock();
        var limiter = Limiter(2, clock);
        var user = Guid.NewGuid();

        Assert.True(Ask(limiter, user).IsStarted);       // 09:00:00
        clock.Now = clock.Now.AddSeconds(20);
        Assert.True(Ask(limiter, user).IsStarted);       // 09:00:20
        clock.Now = clock.Now.AddSeconds(5);

        var refused = Ask(limiter, user);                // 09:00:25
        Assert.Equal(TimeSpan.FromSeconds(35), refused.RetryAfter);
        Assert.Contains("wait 35 seconds", refused.RefusedMessage);

        clock.Now = clock.Now.AddSeconds(34);
        Assert.False(Ask(limiter, user).IsStarted);      // 09:00:59, one second early
        clock.Now = clock.Now.AddSeconds(1);
        var again = Ask(limiter, user);                  // 09:01:00, the first question no longer counts
        Assert.True(again.IsStarted);
        Assert.Equal(0, again.QuestionsLeft);
    }
}
