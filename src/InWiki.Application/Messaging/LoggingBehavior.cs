using System.Diagnostics;
using Microsoft.Extensions.Logging;

namespace InWiki.Application.Messaging;

/// <summary>
/// Logs every command and query with how long it took, and the reason when it failed.
/// The message itself isn't logged, because it can contain passwords.
/// </summary>
public sealed class LoggingBehavior<TRequest, TResponse>(ILogger<LoggingBehavior<TRequest, TResponse>> logger)
    : IPipelineBehavior<TRequest, TResponse>
{
    public async Task<TResponse> HandleAsync(TRequest request, Func<Task<TResponse>> next, CancellationToken ct)
    {
        var name = typeof(TRequest).Name;
        var started = Stopwatch.GetTimestamp();
        try
        {
            var response = await next();
            var elapsed = Stopwatch.GetElapsedTime(started).TotalMilliseconds;
            if (response is Result { Error: { } error })
                logger.LogInformation("{Request} failed in {Elapsed:0} ms: {Kind} {Message}", name, elapsed, error.Kind, error.Message);
            else
                logger.LogDebug("{Request} handled in {Elapsed:0} ms", name, elapsed);
            return response;
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            logger.LogError(ex, "{Request} threw after {Elapsed:0} ms", name, Stopwatch.GetElapsedTime(started).TotalMilliseconds);
            throw;
        }
    }
}
