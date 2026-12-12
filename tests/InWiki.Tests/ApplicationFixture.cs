using InWiki.Application;
using InWiki.Application.Messaging;
using InWiki.Application.Users;
using InWiki.Core;
using InWiki.Core.Documents;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;

namespace InWiki.Tests;

/// <summary>
/// The real application layer (dispatcher, behaviors, handlers) on a temporary SQLite database,
/// as the API sets it up. Each test class gets its own empty database.
/// </summary>
public sealed class ApplicationFixture : IAsyncDisposable
{
    private readonly ServiceProvider provider;

    public ApplicationFixture()
    {
        DataPath = Directory.CreateTempSubdirectory("inwiki-app-").FullName;
        var options = new InWikiOptions { DataPath = DataPath };

        var services = new ServiceCollection();
        services.AddLogging();
        services.AddSingleton(Microsoft.Extensions.Options.Options.Create(options));
        services.AddDbContextFactory<InWikiDbContext>(o => o.UseSqlite($"Data Source={Path.Combine(DataPath, "test.db")};Pooling=False"));
        services.AddSingleton(new SetupCodeService(options, DataPath, NullLogger<SetupCodeService>.Instance));
        services.AddApplication();
        Services = services;
        provider = services.BuildServiceProvider(new ServiceProviderOptions { ValidateScopes = true });

        using var db = provider.GetRequiredService<IDbContextFactory<InWikiDbContext>>().CreateDbContext();
        DatabaseMigrator.MigrateAsync(db).GetAwaiter().GetResult();
    }

    public string DataPath { get; }
    public IServiceCollection Services { get; }

    /// <summary>A sender in its own scope, like one HTTP request.</summary>
    public ISender Sender() => provider.CreateScope().ServiceProvider.GetRequiredService<ISender>();

    public T Get<T>() where T : notnull => provider.GetRequiredService<T>();

    public async ValueTask DisposeAsync()
    {
        await provider.DisposeAsync();
        Directory.Delete(DataPath, recursive: true);
    }
}
