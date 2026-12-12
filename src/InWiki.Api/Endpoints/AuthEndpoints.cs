using System.Security.Claims;
using InWiki.Api.Services;
using InWiki.Core.Users;

namespace InWiki.Api.Endpoints;

public sealed record UserDto(Guid Id, string Name, string Email, string Role, bool IsOwner, DateTime CreatedAt)
{
    public static UserDto From(User u) =>
        new(u.Id, u.Name, u.Email, u.Role.ToString(), UserRoles.IsOwner(u.Role), DateTime.SpecifyKind(u.CreatedAt, DateTimeKind.Utc));
}

public sealed record LoginRequest(string Email, string Password);
public sealed record SetupRequest(string Name, string Email, string Password);
public sealed record ChangePasswordRequest(string CurrentPassword, string NewPassword);
public sealed record LoginResponse(string Token, DateTime ExpiresAt, UserDto User);
public sealed record SetupStatus(bool SetupRequired);

public static class Policies
{
    /// <summary>CEO, CTO and HR: may manage documents and users.</summary>
    public const string Owner = "Owner";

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

        // The very first visitor creates the CEO account. After that, owners add everyone else.
        group.MapGet("/setup", async (UserService users, CancellationToken ct) =>
            new SetupStatus(!await users.AnyUsersAsync(ct)));

        group.MapPost("/setup", async (SetupRequest request, UserService users, TokenService tokens, CancellationToken ct) =>
        {
            var result = await users.SetUpFirstOwnerAsync(request.Name, request.Email, request.Password, ct);
            return result.User is null ? Problem(result.Error!) : Results.Ok(SignedIn(result.User, tokens));
        })
        .RequireRateLimiting(Policies.SignInLimit);

        group.MapPost("/login", async (LoginRequest request, UserService users, TokenService tokens, CancellationToken ct) =>
        {
            var user = await users.SignInAsync(request.Email ?? "", request.Password ?? "", ct);
            return user is null
                ? Results.Problem(detail: "Wrong email or password.", statusCode: StatusCodes.Status401Unauthorized)
                : Results.Ok(SignedIn(user, tokens));
        })
        .RequireRateLimiting(Policies.SignInLimit);

        group.MapGet("/me", async (ClaimsPrincipal principal, UserService users, CancellationToken ct) =>
            await users.FindAsync(principal.GetUserId(), ct) is { } user ? Results.Ok(UserDto.From(user)) : Results.Unauthorized())
            .RequireAuthorization();

        group.MapPost("/password", async (ChangePasswordRequest request, ClaimsPrincipal principal, UserService users, CancellationToken ct) =>
        {
            var result = await users.ChangeOwnPasswordAsync(principal.GetUserId(), request.CurrentPassword ?? "", request.NewPassword, ct);
            return result.User is null ? Problem(result.Error!) : Results.NoContent();
        })
        .RequireAuthorization()
        .RequireRateLimiting(Policies.SignInLimit);
    }

    internal static IResult Problem(string message) =>
        Results.Problem(detail: message, statusCode: StatusCodes.Status400BadRequest);

    private static LoginResponse SignedIn(User user, TokenService tokens)
    {
        var (token, expiresAt) = tokens.CreateToken(user);
        return new LoginResponse(token, expiresAt, UserDto.From(user));
    }
}
