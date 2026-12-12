using System.Security.Claims;
using InWiki.Application.Messaging;
using InWiki.Application.Users.Commands;
using InWiki.Application.Users.Queries;
using InWiki.Core.Users;

namespace InWiki.Api.Endpoints;

public sealed record CreateUserRequest(string Name, string? JobTitle, string Email, string Role, string Password);
public sealed record InviteUserRequest(string Name, string? JobTitle, string Email, string Role);
public sealed record UpdateUserRequest(string Role, string? JobTitle);
public sealed record ResetPasswordRequest(string NewPassword);

public static class UserEndpoints
{
    public static void MapUserEndpoints(this IEndpointRouteBuilder app)
    {
        // Only admins can see and manage accounts.
        var group = app.MapGroup("/api/users").WithTags("Users").RequireAuthorization(Policies.ManageUsers);

        group.MapGet("/", (ISender sender, CancellationToken ct) => sender.QueryAsync(new ListUsersQuery(), ct));

        group.MapPost("/", async (CreateUserRequest request, ISender sender, CancellationToken ct) =>
        {
            if (!TryParseRole(request.Role, out var role)) return UnknownRole.ToProblem();

            var command = new CreateUserCommand(request.Name, request.JobTitle, request.Email, role, request.Password);
            return (await sender.SendAsync(command, ct)).Match(user => Results.Created($"/api/users/{user.Id}", user));
        });

        // Adds someone without a password and emails them a link to choose their own.
        group.MapPost("/invite", async (InviteUserRequest request, ClaimsPrincipal principal, ISender sender, CancellationToken ct) =>
        {
            if (!TryParseRole(request.Role, out var role)) return UnknownRole.ToProblem();

            var command = new InviteUserCommand(request.Name, request.JobTitle, request.Email, role, principal.GetUserId());
            return (await sender.SendAsync(command, ct)).Match(invitation => Results.Created($"/api/users/{invitation.User.Id}", invitation));
        });

        group.MapPost("/{id:guid}/invite", async (Guid id, ClaimsPrincipal principal, ISender sender, CancellationToken ct) =>
            (await sender.SendAsync(new ResendInvitationCommand(id, principal.GetUserId()), ct)).Match(Results.Ok));

        group.MapPut("/{id:guid}", async (Guid id, UpdateUserRequest request, ClaimsPrincipal principal, ISender sender, CancellationToken ct) =>
        {
            if (!TryParseRole(request.Role, out var role)) return UnknownRole.ToProblem();

            var command = new UpdateUserCommand(id, role, request.JobTitle, principal.GetUserId());
            return (await sender.SendAsync(command, ct)).Match(Results.Ok);
        });

        group.MapPost("/{id:guid}/password", async (Guid id, ResetPasswordRequest request, ISender sender, CancellationToken ct) =>
            (await sender.SendAsync(new ResetPasswordCommand(id, request.NewPassword), ct)).Match(Results.NoContent));

        group.MapDelete("/{id:guid}", async (Guid id, ClaimsPrincipal principal, ISender sender, CancellationToken ct) =>
            (await sender.SendAsync(new DeleteUserCommand(id, principal.GetUserId()), ct)).Match(Results.NoContent));
    }

    private static readonly Error UnknownRole = Error.Validation("Choose a role: Admin, Editor or Member.");

    // Enum.TryParse also accepts numbers like "7", so check the value is a real role.
    private static bool TryParseRole(string? value, out UserRole role) =>
        Enum.TryParse(value, ignoreCase: true, out role) && Enum.IsDefined(role) && !int.TryParse(value, out _);
}
