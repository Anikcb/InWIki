using InWiki.Api.Endpoints;
using InWiki.Api.Services;
using InWiki.Application;
using InWiki.Application.Messaging;
using InWiki.Application.Users;
using InWiki.Application.Users.Queries;
using InWiki.Core;
using InWiki.Core.Chat;
using InWiki.Core.Documents;
using InWiki.Core.Ingestion;
using InWiki.Core.Retrieval;
using InWiki.Core.Users;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.AI;
using Microsoft.IdentityModel.Tokens;
using OllamaSharp;
using Qdrant.Client;
using System.Threading.RateLimiting;

var builder = WebApplication.CreateBuilder(args);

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
builder.Services.AddSingleton<IDocumentAccessIndex>(sp => sp.GetRequiredService<QdrantVectorStore>());
builder.Services.AddSingleton<IngestionService>();
builder.Services.AddSingleton<RagChatService>();

// CQRS: commands, queries, their handlers and validators, and the dispatcher (ISender).
builder.Services.AddApplication();

// Email for invitations and password resets, through the company's mail server.
builder.Services.AddSingleton<InWiki.Application.Email.IEmailSender, SmtpEmailSender>();
builder.Services.AddHostedService<EmailWorker>();
builder.Services.AddSingleton(sp => new SetupCodeService(settings, dataPath, sp.GetRequiredService<ILogger<SetupCodeService>>()));
builder.Services.AddHostedService<AiSetupService>();
builder.Services.AddHostedService<IngestionWorker>();

// Sign-in: the API issues a signed token (JWT) and the Angular app sends it with every request.
var signingKey = TokenService.LoadKey(settings, dataPath);
builder.Services.AddSingleton(new TokenService(signingKey, settings));
builder.Services.AddAuthentication(JwtBearerDefaults.AuthenticationScheme).AddJwtBearer(o =>
{
    o.MapInboundClaims = false;
    o.TokenValidationParameters = new TokenValidationParameters
    {
        ValidIssuer = TokenService.Issuer,
        ValidAudience = TokenService.Audience,
        IssuerSigningKey = signingKey,
        ClockSkew = TimeSpan.FromMinutes(1),
        NameClaimType = TokenService.NameClaim,
        RoleClaimType = TokenService.RoleClaim,
    };
    o.Events = new JwtBearerEvents
    {
        // A token stays valid for hours, so check the account still exists with the same role and
        // password (security stamp). A removed user, a new role or a new password takes effect at once.
        OnTokenValidated = async context =>
        {
            var sender = context.HttpContext.RequestServices.GetRequiredService<ISender>();
            var id = context.Principal?.FindFirst(TokenService.IdClaim)?.Value;
            var role = context.Principal?.FindFirst(TokenService.RoleClaim)?.Value;
            var stamp = context.Principal?.FindFirst(TokenService.StampClaim)?.Value;
            var session = Guid.TryParse(id, out var userId)
                ? await sender.QueryAsync(new GetSessionQuery(userId), context.HttpContext.RequestAborted)
                : null;
            if (session is null || session.Role != role || session.SecurityStamp != stamp)
            {
                context.Fail("The account was changed or removed. Please sign in again.");
            }
        },
    };
});
builder.Services.AddAuthorizationBuilder()
    .AddPolicy(Policies.ManageDocuments, p => p.RequireAssertion(c => HasRole(c.User, UserRoles.CanManageDocuments)))
    .AddPolicy(Policies.ManageUsers, p => p.RequireAssertion(c => HasRole(c.User, UserRoles.CanManageUsers)));

static bool HasRole(System.Security.Claims.ClaimsPrincipal user, Func<UserRole, bool> allowed) =>
    Enum.TryParse<UserRole>(user.FindFirst(TokenService.RoleClaim)?.Value, out var role) && allowed(role);

// At most 10 sign-in attempts per minute from one address.
builder.Services.AddRateLimiter(o =>
{
    o.RejectionStatusCode = StatusCodes.Status429TooManyRequests;
    o.AddPolicy(Policies.SignInLimit, context => RateLimitPartition.GetFixedWindowLimiter(
        context.Connection.RemoteIpAddress?.ToString() ?? "unknown",
        _ => new FixedWindowRateLimiterOptions { PermitLimit = 10, Window = TimeSpan.FromMinutes(1) }));
});

builder.Services.AddProblemDetails();
builder.Services.AddOpenApi();

var app = builder.Build();

using (var scope = app.Services.CreateScope())
{
    var dbFactory = scope.ServiceProvider.GetRequiredService<IDbContextFactory<InWikiDbContext>>();
    using var db = dbFactory.CreateDbContext();
    await DatabaseMigrator.MigrateAsync(db);

    // Until the first admin exists, show the one-time setup code in the log.
    if (!await db.Users.AnyAsync())
    {
        scope.ServiceProvider.GetRequiredService<SetupCodeService>().Prepare();
    }

    // Checks InWiki:PublicUrl at startup instead of on the first email.
    scope.ServiceProvider.GetRequiredService<OneTimeLinks>();
    if (!scope.ServiceProvider.GetRequiredService<InWiki.Application.Email.IEmailSender>().IsConfigured)
    {
        app.Logger.LogInformation("Email isn't set up (InWiki:Smtp:Host). Invitations show a link to copy, and \"Forgot password\" links go to this log.");
    }
}

app.UseExceptionHandler();
app.MapOpenApi();

app.UseAuthentication();
app.UseAuthorization();
app.UseRateLimiter();

app.MapAuthEndpoints();
app.MapUserEndpoints();
app.MapDocumentEndpoints();
app.MapChatEndpoints();

// In Docker the built Angular app is copied into wwwroot and served from here.
// In development it runs on its own dev server (npm start) and proxies /api to this app.
app.UseDefaultFiles();
app.UseStaticFiles();
app.MapFallbackToFile("index.html");

app.Run();
