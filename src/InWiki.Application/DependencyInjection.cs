using InWiki.Application.Chat;
using InWiki.Application.Documents;
using InWiki.Application.Email;
using InWiki.Application.Messaging;
using InWiki.Application.Status;
using InWiki.Application.Users;
using InWiki.Core.Users;
using Microsoft.AspNetCore.Identity;
using Microsoft.Extensions.DependencyInjection;

namespace InWiki.Application;

public static class DependencyInjection
{
    private static readonly Type[] HandlerInterfaces =
    [
        typeof(ICommandHandler<,>),
        typeof(IQueryHandler<,>),
        typeof(IStreamQueryHandler<,>),
        typeof(IValidator<>),
    ];

    /// <summary>
    /// Registers the dispatcher, the pipeline behaviors and every command and query handler in this
    /// project, with their validators. A new use case only needs its classes: it is picked up here.
    /// </summary>
    public static IServiceCollection AddApplication(this IServiceCollection services)
    {
        services.AddScoped<ISender, Dispatcher>();
        services.AddSingleton<IPasswordHasher<User>, PasswordHasher<User>>();
        services.AddSingleton<IngestionQueue>();
        services.AddSingleton<AiStatus>();
        services.AddSingleton<EmailQueue>();
        services.AddSingleton<OneTimeLinks>();
        services.AddSingleton<ChatLimiter>();
        services.AddTransient<Users.Commands.InvitationSender>();

        // Behaviors run in this order around every command and query: log, then validate.
        services.AddTransient(typeof(IPipelineBehavior<,>), typeof(LoggingBehavior<,>));
        services.AddTransient(typeof(IPipelineBehavior<,>), typeof(ValidationBehavior<,>));
        return services.AddHandlersFrom(typeof(DependencyInjection).Assembly);
    }

    public static IServiceCollection AddHandlersFrom(this IServiceCollection services, System.Reflection.Assembly assembly)
    {
        var handlers =
            from type in assembly.GetTypes()
            where type is { IsClass: true, IsAbstract: false, IsGenericTypeDefinition: false }
            from contract in type.GetInterfaces()
            where contract.IsGenericType && HandlerInterfaces.Contains(contract.GetGenericTypeDefinition())
            select (contract, type);

        foreach (var (contract, type) in handlers)
        {
            services.AddTransient(contract, type);
        }
        return services;
    }
}
