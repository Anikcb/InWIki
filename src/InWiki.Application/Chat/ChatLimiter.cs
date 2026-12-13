using System.Collections.Concurrent;
using System.Threading.RateLimiting;
using InWiki.Core;
using Microsoft.Extensions.Options;

namespace InWiki.Application.Chat;

/// <summary>
/// Keeps one person from flooding the AI model, which everyone shares: at most
/// <see cref="InWikiOptions.ChatLimitPerMinute"/> questions a minute, and one answer at a time.
/// Counted per account, not per computer, so a whole office behind one address isn't limited together.
/// </summary>
public sealed class ChatLimiter : IDisposable
{
    private readonly PartitionedRateLimiter<Guid>? perMinute;
    private readonly ConcurrentDictionary<Guid, byte> answering = new();

    public ChatLimiter(IOptions<InWikiOptions> options)
    {
        var limit = options.Value.ChatLimitPerMinute;
        if (limit <= 0) return; // 0 turns the per-minute limit off.

        perMinute = PartitionedRateLimiter.Create<Guid, Guid>(userId => RateLimitPartition.GetSlidingWindowLimiter(
            userId,
            _ => new SlidingWindowRateLimiterOptions
            {
                PermitLimit = limit,
                Window = TimeSpan.FromMinutes(1),
                SegmentsPerWindow = 6, // frees up questions every 10 seconds, not all at once after a minute
                QueueLimit = 0,
                AutoReplenishment = true,
            }));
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

        if (countsTowardLimit && perMinute is not null)
        {
            using var lease = perMinute.AttemptAcquire(userId);
            if (!lease.IsAcquired)
            {
                answering.TryRemove(userId, out _);
                var wait = lease.TryGetMetadata(MetadataName.RetryAfter, out var retryAfter) ? retryAfter : TimeSpan.FromSeconds(10);
                var seconds = Math.Max(1, (int)Math.Ceiling(wait.TotalSeconds));
                return ChatStart.Refused(
                    $"You're asking very quickly. Please wait {seconds} seconds and try again.", TimeSpan.FromSeconds(seconds));
            }
        }

        return ChatStart.Started(new Slot(() => answering.TryRemove(userId, out _)));
    }

    public void Dispose() => perMinute?.Dispose();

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
public sealed record ChatStart(IDisposable? Slot, string? RefusedMessage, TimeSpan? RetryAfter)
{
    public bool IsStarted => Slot is not null;

    public static ChatStart Started(IDisposable slot) => new(slot, null, null);

    public static ChatStart Refused(string message, TimeSpan? retryAfter) => new(null, message, retryAfter);
}
