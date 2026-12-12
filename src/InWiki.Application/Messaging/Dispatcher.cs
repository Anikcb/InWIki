using System.Collections.Concurrent;
using Microsoft.Extensions.DependencyInjection;

namespace InWiki.Application.Messaging;

/// <summary>
/// Finds the handler for a command or query in the DI container and runs it inside the pipeline
/// behaviors. The caller only knows the message type, so generic handler types are built once per
/// message type with reflection and cached; after that, calls are ordinary virtual calls.
/// </summary>
public sealed class Dispatcher(IServiceProvider services) : ISender
{
    private static readonly ConcurrentDictionary<Type, object> Invokers = new();

    public Task<TResponse> SendAsync<TResponse>(ICommand<TResponse> command, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(command);
        var invoker = (RequestInvoker<TResponse>)Invokers.GetOrAdd(command.GetType(), type =>
            Activator.CreateInstance(typeof(CommandInvoker<,>).MakeGenericType(type, typeof(TResponse)))!);
        return invoker.InvokeAsync(command, services, ct);
    }

    public Task<TResponse> QueryAsync<TResponse>(IQuery<TResponse> query, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(query);
        var invoker = (RequestInvoker<TResponse>)Invokers.GetOrAdd(query.GetType(), type =>
            Activator.CreateInstance(typeof(QueryInvoker<,>).MakeGenericType(type, typeof(TResponse)))!);
        return invoker.InvokeAsync(query, services, ct);
    }

    public IAsyncEnumerable<TItem> StreamAsync<TItem>(IStreamQuery<TItem> query, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(query);
        var invoker = (StreamInvoker<TItem>)Invokers.GetOrAdd(query.GetType(), type =>
            Activator.CreateInstance(typeof(StreamQueryInvoker<,>).MakeGenericType(type, typeof(TItem)))!);
        return invoker.Invoke(query, services, ct);
    }

    private abstract class RequestInvoker<TResponse>
    {
        public abstract Task<TResponse> InvokeAsync(object request, IServiceProvider services, CancellationToken ct);

        /// <summary>Wraps the handler in the behaviors, so the first registered behavior runs first.</summary>
        protected static Task<TResponse> RunPipeline<TRequest>(
            TRequest request, IServiceProvider services, Func<Task<TResponse>> handler, CancellationToken ct)
        {
            var behaviors = services.GetServices<IPipelineBehavior<TRequest, TResponse>>().Reverse();
            var next = handler;
            foreach (var behavior in behaviors)
            {
                var inner = next;
                next = () => behavior.HandleAsync(request, inner, ct);
            }
            return next();
        }
    }

    private sealed class CommandInvoker<TCommand, TResponse> : RequestInvoker<TResponse>
        where TCommand : ICommand<TResponse>
    {
        public override Task<TResponse> InvokeAsync(object request, IServiceProvider services, CancellationToken ct)
        {
            var command = (TCommand)request;
            var handler = services.GetRequiredService<ICommandHandler<TCommand, TResponse>>();
            return RunPipeline(command, services, () => handler.HandleAsync(command, ct), ct);
        }
    }

    private sealed class QueryInvoker<TQuery, TResponse> : RequestInvoker<TResponse>
        where TQuery : IQuery<TResponse>
    {
        public override Task<TResponse> InvokeAsync(object request, IServiceProvider services, CancellationToken ct)
        {
            var query = (TQuery)request;
            var handler = services.GetRequiredService<IQueryHandler<TQuery, TResponse>>();
            return RunPipeline(query, services, () => handler.HandleAsync(query, ct), ct);
        }
    }

    private abstract class StreamInvoker<TItem>
    {
        public abstract IAsyncEnumerable<TItem> Invoke(object request, IServiceProvider services, CancellationToken ct);
    }

    private sealed class StreamQueryInvoker<TQuery, TItem> : StreamInvoker<TItem>
        where TQuery : IStreamQuery<TItem>
    {
        public override IAsyncEnumerable<TItem> Invoke(object request, IServiceProvider services, CancellationToken ct) =>
            services.GetRequiredService<IStreamQueryHandler<TQuery, TItem>>().HandleAsync((TQuery)request, ct);
    }
}
