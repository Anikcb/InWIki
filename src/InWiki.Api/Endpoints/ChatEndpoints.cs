using System.Net.ServerSentEvents;
using System.Runtime.CompilerServices;
using System.Security.Claims;
using System.Text.Json;
using InWiki.Application.Chat;
using InWiki.Application.Chat.Commands;
using InWiki.Application.Chat.Queries;
using InWiki.Application.Messaging;
using InWiki.Application.Status;
using InWiki.Api.Services;
using InWiki.Core.Chat;
using InWiki.Core.Documents;
using InWiki.Core.Users;

namespace InWiki.Api.Endpoints;

/// <summary>A question. Without a conversation id, it starts a new chat.</summary>
public sealed record ChatRequest(string Question, Guid? ConversationId);

public sealed record RenameConversationRequest(string Title);

public static class ChatEndpoints
{
    public const string StoppedMessage = "The answer was stopped before it was finished.";

    public static void MapChatEndpoints(this IEndpointRouteBuilder app)
    {
        app.MapGet("/api/status", (ISender sender, CancellationToken ct) => sender.QueryAsync(new GetStatusQuery(), ct))
            .WithTags("Status")
            .RequireAuthorization();

        // Saves the question, then streams the answer as Server-Sent Events:
        //   "conversation" once (the chat's id and title), "sources" once, many "token" events,
        //   then "done" (cited numbers) or "error". The answer is saved when the stream ends.
        app.MapPost("/api/chat", async (
            ChatRequest request, ClaimsPrincipal principal, ISender sender, ChatLimiter limiter, HttpContext http, CancellationToken ct) =>
        {
            var userId = principal.GetUserId();

            // Checked before anything is saved, so a refused question doesn't end up in the chat.
            var start = limiter.TryStart(userId, countsTowardLimit: !SmallTalk.IsSmallTalk(request.Question ?? ""));
            if (!start.IsStarted)
            {
                if (start.RetryAfter is { } wait) http.Response.Headers.RetryAfter = ((int)wait.TotalSeconds).ToString();
                return Results.Problem(statusCode: StatusCodes.Status429TooManyRequests, title: "Too many questions",
                    detail: start.RefusedMessage, extensions: new Dictionary<string, object?>
                    {
                        // So the page can count down and explain the limit.
                        ["retryAfterSeconds"] = start.RetryAfter is { } w ? (int)w.TotalSeconds : null,
                        ["limitPerMinute"] = limiter.LimitPerMinute,
                    });
            }

            // So the page can warn before someone runs out.
            if (start.QuestionsLeft is { } left)
            {
                http.Response.Headers["X-Questions-Left"] = left.ToString();
                http.Response.Headers["X-Questions-Per-Minute"] = limiter.LimitPerMinute.ToString();
            }

            // Freed when the answer is saved, and in any case when the request ends, however it ends
            // (an error, or the browser closing before the answer even started), so nobody stays locked out.
            var slot = start.Slot!;
            http.Response.RegisterForDispose(slot);

            var started = await sender.SendAsync(new StartChatTurnCommand(userId, request.ConversationId, request.Question ?? ""), ct);
            if (!started.IsSuccess) return started.Error!.ToProblem();

            // Which documents this person may get answers from comes from their sign-in, never from the question.
            var scope = new SearchScope(userId, principal.CanSeeSources());
            var ask = new AskQuestionQuery(request.Question!.Trim(), started.Value.History, scope,
                principal.FindFirstValue(TokenService.NameClaim), principal.CanSeeSources());
            return TypedResults.ServerSentEvents(AnswerAndSave(started.Value, ask, userId, sender, slot, ct));
        })
        .WithTags("Chat")
        .RequireAuthorization();

        // Each user sees only their own chats.
        var conversations = app.MapGroup("/api/conversations").WithTags("Chat").RequireAuthorization();

        conversations.MapGet("/", (ClaimsPrincipal principal, ISender sender, CancellationToken ct) =>
            sender.QueryAsync(new ListConversationsQuery(principal.GetUserId()), ct));

        conversations.MapGet("/{id:guid}", async (Guid id, ClaimsPrincipal principal, ISender sender, CancellationToken ct) =>
            (await sender.QueryAsync(new GetConversationQuery(principal.GetUserId(), id, principal.CanSeeSources()), ct)).Match(Results.Ok));

        conversations.MapPut("/{id:guid}", async (Guid id, RenameConversationRequest request, ClaimsPrincipal principal, ISender sender, CancellationToken ct) =>
            (await sender.SendAsync(new RenameConversationCommand(principal.GetUserId(), id, request.Title), ct)).Match(Results.Ok));

        conversations.MapDelete("/{id:guid}", async (Guid id, ClaimsPrincipal principal, ISender sender, CancellationToken ct) =>
            (await sender.SendAsync(new DeleteConversationCommand(principal.GetUserId(), id), ct)).Match(Results.NoContent));
    }

    private static async IAsyncEnumerable<SseItem<string>> AnswerAndSave(
        ChatTurnStarted turn, AskQuestionQuery ask, Guid userId, ISender sender, IDisposable slot, [EnumeratorCancellation] CancellationToken ct)
    {
        yield return Event("conversation", new { id = turn.ConversationId, title = turn.Title });

        var text = "";
        IReadOnlyList<SourceResponse> sources = [];
        IReadOnlyList<int> cited = [];
        string? error = null;
        var finished = false;
        try
        {
            await foreach (var e in sender.StreamAsync(ask, ct).WithCancellation(ct))
            {
                switch (e.Data)
                {
                    case IReadOnlyList<SourceResponse> found: sources = found; break;
                    case string token when e.Type == "token": text += token; break;
                    case IReadOnlyList<int> numbers: cited = numbers; finished = true; break;
                    case string message when e.Type == "error": error = message; finished = true; break;
                }
                yield return Event(e.Type, e.Data);
            }
        }
        finally
        {
            // Runs even when the browser disconnects, so a stopped answer is kept with what it had.
            if (!finished) error ??= StoppedMessage;
            try
            {
                await sender.SendAsync(new SaveAnswerCommand(userId, turn.ConversationId, text, sources, cited, error), CancellationToken.None);
            }
            finally
            {
                slot.Dispose(); // this person may ask again
            }
        }
    }

    /// <summary>
    /// Only Editors and Admins see where answers come from (passages, file names, citations).
    /// Members get the answer alone, because documents can hold things like everyone's salaries.
    /// </summary>
    private static bool CanSeeSources(this ClaimsPrincipal user) =>
        Enum.TryParse<UserRole>(user.FindFirstValue(TokenService.RoleClaim), out var role) && UserRoles.CanManageDocuments(role);

    // Every payload is JSON, so text with line breaks survives the SSE format unchanged.
    private static SseItem<string> Event(string type, object data) =>
        new(JsonSerializer.Serialize(data, JsonSerializerOptions.Web), type);
}
