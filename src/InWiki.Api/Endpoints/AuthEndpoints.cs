using System.Security.Claims;
using InWiki.Api.Services;
using InWiki.Application.Messaging;
using InWiki.Application.Users;
using InWiki.Application.Users.Commands;
using InWiki.Application.Users.Queries;

namespace InWiki.Api.Endpoints;

public sealed record LoginRequest(string Email, string Password);
public sealed record SetupRequest(string SetupCode, string Name, string? JobTitle, string Email, string Password);
public sealed record ChangePasswordRequest(string CurrentPassword, string NewPassword);
public sealed record LoginResponse(string Token, DateTime ExpiresAt, UserResponse User);

public static class Policies
{
    /// <summary>Editors and admins: may upload and manage documents.</summary>
    public const string ManageDocuments = "ManageDocuments";

    /// <summary>Admins: may manage user accounts and roles.</summary>
    public const string ManageUsers = "ManageUsers";

    /// <summary>Rate limit for sign-in attempts, to slow down password guessing.</summary>
    public const string SignInLimit = "sign-in";
}

public static class ClaimsPrincipalExtensions
{
    public static Guid GetUserId(this ClaimsPrincipal user) =>
        Guid.Parse(user.FindFirstValue(TokenService.IdClaim) ?? throw new InvalidOperationException("Not signed in."));
}

public static class AuthEndpoints
{
    public static void MapAuthEndpoints(this IEndpointRouteBuilder app)
    {
        var group = app.MapGroup("/api/auth").WithTags("Auth");

        group.MapGet("/setup", (ISender sender, CancellationToken ct) => sender.QueryAsync(new GetSetupStatusQuery(), ct));

        // The first account is created here, as Admin, with the one-time setup code from the server log.
        group.MapPost("/setup", async (SetupRequest request, ISender sender, TokenService tokens, CancellationToken ct) =>
        {
            var command = new SetUpFirstAdminCommand(request.SetupCode, request.Name, request.JobTitle, request.Email, request.Password);
            return (await sender.SendAsync(command, ct)).Match(user => Results.Ok(SignedIn(user, tokens)));
        })
        .RequireRateLimiting(Policies.SignInLimit);

        group.MapPost("/login", async (LoginRequest request, ISender sender, TokenService tokens, CancellationToken ct) =>
            (await sender.SendAsync(new SignInCommand(request.Email, request.Password), ct))
                .Match(user => Results.Ok(SignedIn(user, tokens))))
        .RequireRateLimiting(Policies.SignInLimit);

        group.MapGet("/me", async (ClaimsPrincipal principal, ISender sender, CancellationToken ct) =>
        {
            var result = await sender.QueryAsync(new GetUserQuery(principal.GetUserId()), ct);
            return result.IsSuccess ? Results.Ok(result.Value) : Results.Unauthorized();
        })
        .RequireAuthorization();

        group.MapPost("/password", async (ChangePasswordRequest request, ClaimsPrincipal principal, ISender sender, CancellationToken ct) =>
            (await sender.SendAsync(new ChangeOwnPasswordCommand(principal.GetUserId(), request.CurrentPassword, request.NewPassword), ct))
                .Match(Results.NoContent))
        .RequireAuthorization()
        .RequireRateLimiting(Policies.SignInLimit);
    }

    private static LoginResponse SignedIn(UserResponse user, TokenService tokens)
    {
        var (token, expiresAt) = tokens.CreateToken(user);
        return new LoginResponse(token, expiresAt, user);
    }
}
