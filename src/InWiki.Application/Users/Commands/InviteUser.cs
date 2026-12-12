using InWiki.Application.Email;
using InWiki.Application.Messaging;
using InWiki.Core.Documents;
using InWiki.Core.Users;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;

namespace InWiki.Application.Users.Commands;

/// <summary>
/// How an invitation went. If the email couldn't be sent (or email isn't set up), <see cref="Link"/>
/// holds the invitation link so the admin can pass it on another way.
/// </summary>
public sealed record InvitationResponse(UserResponse User, bool EmailSent, string? Link, string? EmailError);

/// <summary>
/// An admin adds someone without a password and emails them a link to choose their own.
/// Nobody else ever knows their password, not even the admin.
/// </summary>
public sealed record InviteUserCommand(string Name, string? JobTitle, string Email, UserRole Role, Guid InvitedById)
    : ICommand<Result<InvitationResponse>>;

internal sealed class InviteUserValidator : IValidator<InviteUserCommand>
{
    public Error? Validate(InviteUserCommand command) =>
        UserRules.Name(command.Name) ?? UserRules.JobTitle(command.JobTitle) ?? UserRules.Email(command.Email);
}

internal sealed class InviteUserHandler(
    IDbContextFactory<InWikiDbContext> dbFactory,
    IPasswordHasher<User> hasher,
    InvitationSender invitations) : ICommandHandler<InviteUserCommand, Result<InvitationResponse>>
{
    public async Task<Result<InvitationResponse>> HandleAsync(InviteUserCommand command, CancellationToken ct)
    {
        var user = UserRules.NewUser(command.Name, command.JobTitle, command.Email, command.Role, password: null, hasher);

        await using var db = await dbFactory.CreateDbContextAsync(ct);
        if (await db.Users.AnyAsync(u => u.Email == user.Email, ct))
            return Error.Conflict("A user with this email already exists.");

        db.Users.Add(user);
        await db.SaveChangesAsync(ct);
        return await invitations.SendAsync(db, user, command.InvitedById, ct);
    }
}

/// <summary>An admin sends a new invitation, for example when the first one expired or got lost.</summary>
public sealed record ResendInvitationCommand(Guid UserId, Guid InvitedById) : ICommand<Result<InvitationResponse>>;

internal sealed class ResendInvitationHandler(IDbContextFactory<InWikiDbContext> dbFactory, InvitationSender invitations)
    : ICommandHandler<ResendInvitationCommand, Result<InvitationResponse>>
{
    public async Task<Result<InvitationResponse>> HandleAsync(ResendInvitationCommand command, CancellationToken ct)
    {
        await using var db = await dbFactory.CreateDbContextAsync(ct);
        var user = await db.Users.FirstOrDefaultAsync(u => u.Id == command.UserId, ct);
        if (user is null) return Error.NotFound("User not found.");
        if (user.HasPassword)
            return Error.Conflict($"{user.Name} has already chosen a password. Use Reset password instead.");

        return await invitations.SendAsync(db, user, command.InvitedById, ct);
    }
}

/// <summary>Creates the invitation link and emails it. Shared by inviting and re-inviting.</summary>
internal sealed class InvitationSender(OneTimeLinks links, IEmailSender email, ILogger<InvitationSender> logger)
{
    public async Task<InvitationResponse> SendAsync(InWikiDbContext db, User user, Guid invitedById, CancellationToken ct)
    {
        var link = await links.CreateAsync(db, user.Id, UserTokenPurpose.Invitation, ct);
        var response = UserResponse.From(user);
        if (!email.IsConfigured) return new InvitationResponse(response, EmailSent: false, link, EmailError: null);

        var invitedBy = await db.Users.Where(u => u.Id == invitedById).Select(u => u.Name).FirstOrDefaultAsync(ct) ?? "Your admin";
        try
        {
            // Sent right away (not queued), so the admin learns at once if the mail server refused it.
            await email.SendAsync(EmailTemplates.Invitation(user.Email, user.Name, invitedBy, link, OneTimeLinks.InvitationLifetime), ct);
            return new InvitationResponse(response, EmailSent: true, Link: null, EmailError: null);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            logger.LogError(ex, "Couldn't send an invitation email");
            return new InvitationResponse(response, EmailSent: false, link, $"The email couldn't be sent: {ex.Message}");
        }
    }
}
