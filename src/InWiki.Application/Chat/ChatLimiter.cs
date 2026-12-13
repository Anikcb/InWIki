using System.Collections.Concurrent;
using InWiki.Core;
using Microsoft.Extensions.Options;

namespace InWiki.Application.Chat;

/// <summary>
/// Keeps one person from flooding the AI model, which everyone shares: at most
/// <see cref="InWikiOptions.ChatLimitPerMinute"/> questions a minute, and one answer at a time.
/// Counted per account, not per computer, so a whole office behind one address isn't limited together.
/// </summary>
public sealed class ChatLimiter
{
    private static readonly TimeSpan Window = TimeSpan.FromMinutes(1);

    private readonly TimeProvider clock;
    private readonly ConcurrentDictionary<Guid, byte> answering = new();
    // When each person asked their questions in the last minute, oldest first.
    private readonly ConcurrentDictionary<Guid, Queue<DateTimeOffset>> asked = new();

    /// <summary>Questions allowed a minute, or 0 when there's no limit.</summary>
    public int LimitPerMinute { get; }

    public ChatLimiter(IOptions<InWikiOptions> options, TimeProvider? clock = null)
    {
        this.clock = clock ?? TimeProvider.System;
        LimitPerMinute = Math.Max(0, options.Value.ChatLimitPerMinute); // 0 turns the per-minute limit off.
    }

    /// <summary>
    /// Starts an answer for this person, or says why not. Dispose the returned slot when the answer is
    /// finished, so they can ask again.
    /// </summary>
    /// <param name="countsTowardLimit">False for small talk like "hi", which doesn't use the model.</param>
    public ChatStart TryStart(Guid userId, bool countsTowardLimit)
    {
        if (!answering.TryAdd(userId, 0))
            return ChatStart.Refused("Please wait until the answer you're getting now is finished, then ask again.", null);

        int? left = null;
        if (countsTowardLimit && LimitPerMinute > 0)
        {
            var times = asked.GetOrAdd(userId, _ => new Queue<DateTimeOffset>());
            lock (times)
            {
                var now = clock.GetUtcNow();
                while (times.Count > 0 && now - times.Peek() >= Window) times.Dequeue();

                if (times.Count >= LimitPerMinute)
                {
                    answering.TryRemove(userId, out _);
                    // Exactly when the oldest question of the last minute stops counting.
                    var seconds = Math.Max(1, (int)Math.Ceiling((times.Peek() + Window - now).TotalSeconds));
                    return ChatStart.Refused(
                        $"You can ask up to {LimitPerMinute} questions a minute. Please wait {seconds} seconds and try again.",
                        TimeSpan.FromSeconds(seconds));
                }

                times.Enqueue(now);
                left = LimitPerMinute - times.Count;
            }
        }

        return ChatStart.Started(new Slot(() => answering.TryRemove(userId, out _)), left);
    }

    private sealed class Slot(Action release) : IDisposable
    {
        private int released;

        public void Dispose()
        {
            if (Interlocked.Exchange(ref released, 1) == 0) release();
        }
    }
}

/// <summary>Whether an answer may start: a slot to dispose when it's done, or why not and when to retry.</summary>
/// <param name="QuestionsLeft">How many more questions may be asked right now, when this one counted.</param>
public sealed record ChatStart(IDisposable? Slot, string? RefusedMessage, TimeSpan? RetryAfter, int? QuestionsLeft = null)
{
    public bool IsStarted => Slot is not null;

    public static ChatStart Started(IDisposable slot, int? questionsLeft = null) => new(slot, null, null, questionsLeft);

    public static ChatStart Refused(string message, TimeSpan? retryAfter) => new(null, message, retryAfter);
}
