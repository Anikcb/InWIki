namespace InWiki.Application.Messaging;

/// <summary>Checks one kind of command or query before its handler runs.</summary>
public interface IValidator<in TRequest>
{
    /// <summary>The first broken rule, or null when the request is valid.</summary>
    Error? Validate(TRequest request);
}

/// <summary>
/// Runs the validators of a command or query and stops with a validation failure before the
/// handler is called, so handlers only deal with valid input. It only applies to requests that
/// return a <see cref="Result"/>: the container skips it for others because of the constraint.
/// </summary>
public sealed class ValidationBehavior<TRequest, TResponse>(IEnumerable<IValidator<TRequest>> validators)
    : IPipelineBehavior<TRequest, TResponse>
    where TResponse : IFailure<TResponse>
{
    public Task<TResponse> HandleAsync(TRequest request, Func<Task<TResponse>> next, CancellationToken ct)
    {
        foreach (var validator in validators)
        {
            if (validator.Validate(request) is { } error) return Task.FromResult(TResponse.Failure(error));
        }
        return next();
    }
}
