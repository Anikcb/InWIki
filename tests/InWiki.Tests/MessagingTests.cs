using InWiki.Application;
using InWiki.Application.Messaging;
using Microsoft.Extensions.DependencyInjection;

namespace InWiki.Tests;

public sealed class MessagingTests
{
    // A tiny use case defined here, to test the dispatcher without the database.
    public sealed record Double(int Value) : ICommand<Result<int>>;
    public sealed record Echo(string Text) : IQuery<string>;

    public sealed class DoubleHandler : ICommandHandler<Double, Result<int>>
    {
        public static int Calls;
        public Task<Result<int>> HandleAsync(Double command, CancellationToken ct)
        {
            Calls++;
            return Task.FromResult<Result<int>>(command.Value * 2);
        }
    }

    public sealed class DoubleValidator : IValidator<Double>
    {
        public Error? Validate(Double command) => command.Value < 0 ? Error.Validation("Must not be negative.") : null;
    }

    public sealed class EchoHandler : IQueryHandler<Echo, string>
    {
        public Task<string> HandleAsync(Echo query, CancellationToken ct) => Task.FromResult(query.Text);
    }

    /// <summary>Records the order it runs in, to check behaviors wrap the handler in registration order.</summary>
    public sealed class RecordingBehavior<TRequest, TResponse>(List<string> log) : IPipelineBehavior<TRequest, TResponse>
    {
        public async Task<TResponse> HandleAsync(TRequest request, Func<Task<TResponse>> next, CancellationToken ct)
        {
            log.Add("before");
            var response = await next();
            log.Add("after");
            return response;
        }
    }

    private static (ISender Sender, List<string> Log) Build()
    {
        var log = new List<string>();
        var services = new ServiceCollection().AddLogging().AddSingleton(log);
        services.AddApplication();
        services.AddHandlersFrom(typeof(MessagingTests).Assembly);
        services.AddTransient(typeof(IPipelineBehavior<,>), typeof(RecordingBehavior<,>));
        return (services.BuildServiceProvider().CreateScope().ServiceProvider.GetRequiredService<ISender>(), log);
    }

    [Fact]
    public async Task Command_goes_through_the_behaviors_to_its_handler()
    {
        var (sender, log) = Build();

        var result = await sender.SendAsync(new Double(21));

        Assert.Equal(42, result.Value);
        Assert.Equal(["before", "after"], log);
    }

    [Fact]
    public async Task Failed_validation_skips_the_handler()
    {
        var (sender, log) = Build();
        var calls = DoubleHandler.Calls;

        var result = await sender.SendAsync(new Double(-1));

        Assert.Equal(ErrorKind.Validation, result.Error?.Kind);
        Assert.Equal(calls, DoubleHandler.Calls);
        // Validation runs before the recording behavior, which was registered after it.
        Assert.Empty(log);
    }

    [Fact]
    public async Task Query_without_a_result_type_skips_validation()
    {
        var (sender, _) = Build();

        Assert.Equal("hi", await sender.QueryAsync(new Echo("hi")));
    }

    [Fact]
    public void Failed_result_has_no_value()
    {
        Result<int> result = Error.NotFound("Missing.");

        Assert.False(result.IsSuccess);
        Assert.Throws<InvalidOperationException>(() => result.Value);
    }

    [Fact]
    public void Every_command_and_query_in_the_application_has_exactly_one_handler()
    {
        var services = new ServiceCollection().AddApplication();
        var messages = typeof(DependencyInjection).Assembly.GetTypes()
            .SelectMany(t => t.GetInterfaces().Where(i => i.IsGenericType).Select(i => (Message: t, Contract: i)))
            .Select(x => (x.Message, Handler: x.Contract.GetGenericTypeDefinition() switch
            {
                var d when d == typeof(ICommand<>) => typeof(ICommandHandler<,>),
                var d when d == typeof(IQuery<>) => typeof(IQueryHandler<,>),
                var d when d == typeof(IStreamQuery<>) => typeof(IStreamQueryHandler<,>),
                _ => null,
            }, Response: x.Contract.GetGenericArguments()[0]))
            .Where(x => x.Handler is not null)
            .ToList();

        Assert.NotEmpty(messages);
        foreach (var (message, handler, response) in messages)
        {
            var contract = handler!.MakeGenericType(message, response);
            Assert.True(services.Count(s => s.ServiceType == contract) == 1, $"{message.Name} needs exactly one handler.");
        }
    }
}
