using InWiki.Application;
using InWiki.Application.Email;
using InWiki.Application.Messaging;
using InWiki.Application.Users;
using InWiki.Core;
using InWiki.Core.Documents;
using InWiki.Core.Retrieval;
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
        services.AddSingleton<IEmailSender>(Email);
        services.AddSingleton<DocumentStorage>();
        services.AddSingleton<IDocumentAccessIndex>(AccessIndex);
        services.AddApplication();
        Services = services;
        provider = services.BuildServiceProvider(new ServiceProviderOptions { ValidateScopes = true });

        using var db = provider.GetRequiredService<IDbContextFactory<InWikiDbContext>>().CreateDbContext();
        DatabaseMigrator.MigrateAsync(db).GetAwaiter().GetResult();
    }

    public string DataPath { get; }

    /// <summary>Records emails instead of sending them. Set IsConfigured to false to test without email.</summary>
    public FakeEmailSender Email { get; } = new();

    /// <summary>Records access labels instead of writing them to Qdrant.</summary>
    public FakeAccessIndex AccessIndex { get; } = new();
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

public sealed class FakeEmailSender : IEmailSender
{
    public bool IsConfigured { get; set; } = true;
    public bool Fail { get; set; }
    public List<EmailMessage> Sent { get; } = [];

    public Task SendAsync(EmailMessage message, CancellationToken ct)
    {
        if (Fail) throw new InvalidOperationException("Mail server said no.");
        Sent.Add(message);
        return Task.CompletedTask;
    }
}

public sealed class FakeAccessIndex : IDocumentAccessIndex
{
    public bool Fail { get; set; }
    public Dictionary<Guid, DocumentAccess> Labels { get; } = [];

    public Task SetAccessAsync(Guid documentId, DocumentAccess access, CancellationToken ct)
    {
        if (Fail) throw new InvalidOperationException("Qdrant is down.");
        Labels[documentId] = access;
        return Task.CompletedTask;
    }
}
