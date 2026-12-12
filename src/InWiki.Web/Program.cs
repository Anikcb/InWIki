using Microsoft.AspNetCore.DataProtection;
using InWiki.Core;
using InWiki.Core.Chat;
using InWiki.Core.Documents;
using InWiki.Core.Ingestion;
using InWiki.Core.Retrieval;
using InWiki.Web.Components;
using InWiki.Web.Services;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.AI;
using Microsoft.Extensions.Options;
using OllamaSharp;
using Qdrant.Client;

var builder = WebApplication.CreateBuilder(args);

builder.Services.AddRazorComponents()
    .AddInteractiveServerComponents();

// Settings from appsettings.json or environment variables (InWiki__OllamaUrl etc).
builder.Services.Configure<InWikiOptions>(builder.Configuration.GetSection(InWikiOptions.SectionName));
var settings = builder.Configuration.GetSection(InWikiOptions.SectionName).Get<InWikiOptions>() ?? new InWikiOptions();
var dataPath = Path.GetFullPath(settings.DataPath);
Directory.CreateDirectory(dataPath);

// Keep ASP.NET's encryption keys in the data folder so they survive container rebuilds.
builder.Services.AddDataProtection().PersistKeysToFileSystem(new DirectoryInfo(Path.Combine(dataPath, "keys")));

// SQLite keeps the list of documents and their status.
builder.Services.AddDbContextFactory<InWikiDbContext>(o =>
    o.UseSqlite($"Data Source={Path.Combine(dataPath, "inwiki.db")}"));

// Ollama runs the models. Running a model on CPU can be slow, so allow long requests.
OllamaApiClient CreateOllama(string model) =>
    new(new HttpClient { BaseAddress = new Uri(settings.OllamaUrl), Timeout = TimeSpan.FromMinutes(10) }, model);
builder.Services.AddSingleton(_ => CreateOllama(settings.ChatModel));
builder.Services.AddSingleton<IChatClient>(sp => sp.GetRequiredService<OllamaApiClient>());
builder.Services.AddSingleton<IEmbeddingGenerator<string, Embedding<float>>>(_ => CreateOllama(settings.EmbeddingModel));

// Qdrant stores the chunk vectors (gRPC port 6334).
builder.Services.AddSingleton(_ => new QdrantClient(settings.QdrantHost, settings.QdrantPort));

builder.Services.AddSingleton<DocumentStorage>();
builder.Services.AddSingleton<EmbeddingService>();
builder.Services.AddSingleton<QdrantVectorStore>();
builder.Services.AddSingleton<IngestionService>();
builder.Services.AddSingleton<RagChatService>();
builder.Services.AddSingleton<IngestionQueue>();
builder.Services.AddSingleton<AiStatus>();
builder.Services.AddSingleton<DocumentService>();
builder.Services.AddHostedService<AiSetupService>();
builder.Services.AddHostedService<IngestionWorker>();

var app = builder.Build();

using (var scope = app.Services.CreateScope())
{
    var dbFactory = scope.ServiceProvider.GetRequiredService<IDbContextFactory<InWikiDbContext>>();
    using var db = dbFactory.CreateDbContext();
    db.Database.EnsureCreated();
}

if (!app.Environment.IsDevelopment())
{
    app.UseExceptionHandler("/Error", createScopeForErrors: true);
}
app.UseStatusCodePagesWithReExecute("/not-found", createScopeForStatusCodePages: true);

app.UseAntiforgery();

app.MapStaticAssets();

// Opens the original uploaded file, so users can check a source themselves.
app.MapGet("/documents/{id:guid}/file", async (Guid id, DocumentService documents, DocumentStorage storage) =>
{
    var document = await documents.FindAsync(id);
    return document is null
        ? Results.NotFound()
        : Results.File(storage.GetPath(document.StoredFileName), document.ContentType, enableRangeProcessing: true);
});

app.MapRazorComponents<App>()
    .AddInteractiveServerRenderMode();

app.Run();
