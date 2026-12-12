namespace InWiki.Application.Messaging;

// CQRS: every use case is either a command or a query.
//  - A command changes something (upload a document, add a user) and returns what the caller needs to know.
//  - A query only reads (list documents, answer a question) and never changes anything.
// Each one has exactly one handler. Endpoints send them through ISender and don't know the handler.

/// <summary>A request that changes data.</summary>
public interface ICommand<TResponse>;

/// <summary>A request that only reads data.</summary>
public interface IQuery<TResponse>;

/// <summary>A query whose answer arrives in pieces, like a streamed chat answer.</summary>
public interface IStreamQuery<TItem>;

public interface ICommandHandler<in TCommand, TResponse> where TCommand : ICommand<TResponse>
{
    Task<TResponse> HandleAsync(TCommand command, CancellationToken ct);
}

public interface IQueryHandler<in TQuery, TResponse> where TQuery : IQuery<TResponse>
{
    Task<TResponse> HandleAsync(TQuery query, CancellationToken ct);
}

public interface IStreamQueryHandler<in TQuery, TItem> where TQuery : IStreamQuery<TItem>
{
    IAsyncEnumerable<TItem> HandleAsync(TQuery query, CancellationToken ct);
}

/// <summary>
/// Code that runs around every command and query, such as logging. Behaviors run in the order
/// they were registered; each calls <c>next</c> to continue to the next behavior and finally the handler.
/// </summary>
public interface IPipelineBehavior<in TRequest, TResponse>
{
    Task<TResponse> HandleAsync(TRequest request, Func<Task<TResponse>> next, CancellationToken ct);
}

/// <summary>Sends commands and queries to their handlers.</summary>
public interface ISender
{
    Task<TResponse> SendAsync<TResponse>(ICommand<TResponse> command, CancellationToken ct = default);

    Task<TResponse> QueryAsync<TResponse>(IQuery<TResponse> query, CancellationToken ct = default);

    IAsyncEnumerable<TItem> StreamAsync<TItem>(IStreamQuery<TItem> query, CancellationToken ct = default);
}
