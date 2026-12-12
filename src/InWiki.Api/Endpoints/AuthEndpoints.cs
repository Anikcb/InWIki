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
public sealed record ForgotPasswordRequest(string Email);
public sealed record PasswordLinkRequest(string Token);
public sealed record SetPasswordRequest(string Token, string Password);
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
            return (await sender.SendAsync(command, ct)).Match(signedIn => Results.Ok(SignedIn(signedIn, tokens)));
        })
        .RequireRateLimiting(Policies.SignInLimit);

        group.MapPost("/login", async (LoginRequest request, ISender sender, TokenService tokens, CancellationToken ct) =>
            (await sender.SendAsync(new SignInCommand(request.Email, request.Password), ct))
                .Match(signedIn => Results.Ok(SignedIn(signedIn, tokens))))
        .RequireRateLimiting(Policies.SignInLimit);

        // "Forgot password?". Always answers the same, whether or not the email has an account.
        group.MapPost("/forgot-password", async (ForgotPasswordRequest request, ISender sender, CancellationToken ct) =>
            (await sender.SendAsync(new RequestPasswordResetCommand(request.Email), ct)).Match(Results.NoContent))
        .RequireRateLimiting(Policies.SignInLimit);

        // The link's secret is sent in the body (not the URL), so it stays out of logs.
        group.MapPost("/password-link", async (PasswordLinkRequest request, ISender sender, CancellationToken ct) =>
            (await sender.QueryAsync(new CheckPasswordLinkQuery(request.Token), ct)).Match(Results.Ok))
        .RequireRateLimiting(Policies.SignInLimit);

        // Choose a password from an invitation or reset link, and sign in.
        group.MapPost("/set-password", async (SetPasswordRequest request, ISender sender, TokenService tokens, CancellationToken ct) =>
            (await sender.SendAsync(new SetPasswordWithLinkCommand(request.Token, request.Password), ct))
                .Match(signedIn => Results.Ok(SignedIn(signedIn, tokens))))
        .RequireRateLimiting(Policies.SignInLimit);

        group.MapGet("/me", async (ClaimsPrincipal principal, ISender sender, CancellationToken ct) =>
        {
            var result = await sender.QueryAsync(new GetUserQuery(principal.GetUserId()), ct);
            return result.IsSuccess ? Results.Ok(result.Value) : Results.Unauthorized();
        })
        .RequireAuthorization();

        // Returns a new sign-in token: the new password signs out every other session.
        group.MapPost("/password", async (ChangePasswordRequest request, ClaimsPrincipal principal, ISender sender, TokenService tokens, CancellationToken ct) =>
            (await sender.SendAsync(new ChangeOwnPasswordCommand(principal.GetUserId(), request.CurrentPassword, request.NewPassword), ct))
                .Match(signedIn => Results.Ok(SignedIn(signedIn, tokens))))
        .RequireAuthorization()
        .RequireRateLimiting(Policies.SignInLimit);
    }

    private static LoginResponse SignedIn(SignedInUser signedIn, TokenService tokens)
    {
        var (token, expiresAt) = tokens.CreateToken(signedIn);
        return new LoginResponse(token, expiresAt, signedIn.User);
    }
}
