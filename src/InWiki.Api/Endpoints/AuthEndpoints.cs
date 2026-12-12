using System.Security.Claims;
using InWiki.Api.Services;
using InWiki.Core.Users;

namespace InWiki.Api.Endpoints;

public sealed record UserDto(
    Guid Id,
    string Name,
    string Email,
    string? JobTitle,
    string Role,
    bool CanManageDocuments,
    bool CanManageUsers,
    DateTime CreatedAt)
{
    public static UserDto From(User u) => new(
        u.Id,
        u.Name,
        u.Email,
        u.JobTitle,
        u.Role.ToString(),
        UserRoles.CanManageDocuments(u.Role),
        UserRoles.CanManageUsers(u.Role),
        DateTime.SpecifyKind(u.CreatedAt, DateTimeKind.Utc));
}

public sealed record LoginRequest(string Email, string Password);
public sealed record SetupRequest(string SetupCode, string Name, string? JobTitle, string Email, string Password);
public sealed record ChangePasswordRequest(string CurrentPassword, string NewPassword);
public sealed record LoginResponse(string Token, DateTime ExpiresAt, UserDto User);
public sealed record SetupStatus(bool SetupRequired);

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

        // The first account is created here, as Admin. After that, admins add everyone else.
        group.MapGet("/setup", async (UserService users, CancellationToken ct) =>
            new SetupStatus(!await users.AnyUsersAsync(ct)));

        // Needs the one-time setup code from the server log or configuration, so only the person
        // who installed InWiki can create the first admin.
        group.MapPost("/setup", async (SetupRequest request, UserService users, SetupCodeService setupCodes, TokenService tokens, CancellationToken ct) =>
        {
            if (await users.AnyUsersAsync(ct)) return Problem("InWiki is already set up. Please sign in.");
            if (!setupCodes.IsValid(request.SetupCode)) return Problem("That setup code is wrong. Check the server log for the code.");

            var result = await users.SetUpFirstAdminAsync(request.Name, request.JobTitle, request.Email, request.Password, ct);
            if (result.User is null) return Problem(result.Error!);

            setupCodes.Complete();
            return Results.Ok(SignedIn(result.User, tokens));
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
