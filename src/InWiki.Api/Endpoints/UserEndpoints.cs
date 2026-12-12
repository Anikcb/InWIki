using System.Security.Claims;
using InWiki.Api.Services;
using InWiki.Core.Users;

namespace InWiki.Api.Endpoints;

public sealed record CreateUserRequest(string Name, string Email, string Role, string Password);
public sealed record ChangeRoleRequest(string Role);
public sealed record ResetPasswordRequest(string NewPassword);

public static class UserEndpoints
{
    public static void MapUserEndpoints(this IEndpointRouteBuilder app)
    {
        // Only owners (CEO, CTO, HR) can see and manage accounts.
        var group = app.MapGroup("/api/users").WithTags("Users").RequireAuthorization(Policies.Owner);

        group.MapGet("/", async (UserService users, CancellationToken ct) =>
            (await users.ListAsync(ct)).Select(UserDto.From));

        group.MapPost("/", async (CreateUserRequest request, UserService users, CancellationToken ct) =>
        {
            if (!TryParseRole(request.Role, out var role)) return AuthEndpoints.Problem(UnknownRole);

            var result = await users.CreateAsync(request.Name, request.Email, role, request.Password, ct);
            return result.User is null
                ? AuthEndpoints.Problem(result.Error!)
                : Results.Created($"/api/users/{result.User.Id}", UserDto.From(result.User));
        });

        group.MapPut("/{id:guid}/role", async (Guid id, ChangeRoleRequest request, ClaimsPrincipal principal, UserService users, CancellationToken ct) =>
        {
            if (!TryParseRole(request.Role, out var role)) return AuthEndpoints.Problem(UnknownRole);

            var result = await users.ChangeRoleAsync(id, role, principal.GetUserId(), ct);
            return result.User is null ? AuthEndpoints.Problem(result.Error!) : Results.Ok(UserDto.From(result.User));
        });

        group.MapPost("/{id:guid}/password", async (Guid id, ResetPasswordRequest request, UserService users, CancellationToken ct) =>
        {
            var result = await users.ResetPasswordAsync(id, request.NewPassword, ct);
            return result.User is null ? AuthEndpoints.Problem(result.Error!) : Results.NoContent();
        });

        group.MapDelete("/{id:guid}", async (Guid id, ClaimsPrincipal principal, UserService users, CancellationToken ct) =>
            await users.DeleteAsync(id, principal.GetUserId(), ct) is { } error
                ? AuthEndpoints.Problem(error)
                : Results.NoContent());
    }

    private const string UnknownRole = "Choose a role: Ceo, Cto, Hr or Employee.";

    // Enum.TryParse also accepts numbers like "7", so check the value is a real role.
    private static bool TryParseRole(string? value, out UserRole role) =>
        Enum.TryParse(value, ignoreCase: true, out role) && Enum.IsDefined(role) && !int.TryParse(value, out _);
}
