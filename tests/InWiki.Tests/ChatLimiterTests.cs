using InWiki.Application.Chat;
using InWiki.Core;
using Microsoft.Extensions.Options;

namespace InWiki.Tests;

public class ChatLimiterTests
{
    private static ChatLimiter Limiter(int perMinute) => new(Options.Create(new InWikiOptions { ChatLimitPerMinute = perMinute }));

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
        using var limiter = Limiter(3);
        var user = Guid.NewGuid();

        Assert.True(Ask(limiter, user).IsStarted);
        Assert.True(Ask(limiter, user).IsStarted);
        Assert.True(Ask(limiter, user).IsStarted);
        var refused = Ask(limiter, user);

        Assert.False(refused.IsStarted);
        Assert.Contains("asking very quickly", refused.RefusedMessage);
        Assert.NotNull(refused.RetryAfter);
        Assert.InRange(refused.RetryAfter!.Value.TotalSeconds, 1, 60);
    }

    [Fact]
    public void Each_person_has_their_own_limit()
    {
        using var limiter = Limiter(1);
        var rahim = Guid.NewGuid();
        var sara = Guid.NewGuid();

        Assert.True(Ask(limiter, rahim).IsStarted);
        Assert.False(Ask(limiter, rahim).IsStarted);
        Assert.True(Ask(limiter, sara).IsStarted);
    }

    [Fact]
    public void Small_talk_does_not_count()
    {
        using var limiter = Limiter(1);
        var user = Guid.NewGuid();

        for (var i = 0; i < 5; i++) Assert.True(Ask(limiter, user, counts: false).IsStarted);
        Assert.True(Ask(limiter, user).IsStarted);
    }

    [Fact]
    public void One_answer_at_a_time()
    {
        using var limiter = Limiter(10);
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
        using var limiter = Limiter(2);
        var user = Guid.NewGuid();

        var answering = limiter.TryStart(user, true);
        for (var i = 0; i < 5; i++) Assert.False(limiter.TryStart(user, true).IsStarted);
        answering.Slot!.Dispose();

        Assert.True(Ask(limiter, user).IsStarted); // the refused tries above didn't count
    }

    [Fact]
    public void Zero_turns_the_per_minute_limit_off()
    {
        using var limiter = Limiter(0);
        var user = Guid.NewGuid();

        for (var i = 0; i < 50; i++) Assert.True(Ask(limiter, user).IsStarted);
    }
}
