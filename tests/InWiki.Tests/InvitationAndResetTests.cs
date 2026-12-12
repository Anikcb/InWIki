using System.Text.RegularExpressions;
using InWiki.Application.Email;
using InWiki.Application.Messaging;
using InWiki.Application.Users;
using InWiki.Application.Users.Commands;
using InWiki.Application.Users.Queries;
using InWiki.Core.Documents;
using InWiki.Core.Users;
using Microsoft.EntityFrameworkCore;

namespace InWiki.Tests;

public sealed partial class InvitationAndResetTests : IAsyncLifetime
{
    private readonly ApplicationFixture app = new();
    private SignedInUser admin = null!;

    public async Task InitializeAsync()
    {
        app.Get<SetupCodeService>().Prepare();
        var code = File.ReadAllText(Path.Combine(app.DataPath, "setup-code.txt"));
        admin = (await app.Sender().SendAsync(new SetUpFirstAdminCommand(code, "Ivy Admin", null, "ivy@test.test", "password-1"))).Value;
    }

    public async Task DisposeAsync() => await app.DisposeAsync();

    [GeneratedRegex(@"set-password#token=([A-Za-z0-9_-]+)")]
    private static partial Regex LinkToken();

    private static string TokenFrom(string text) => LinkToken().Match(text).Groups[1].Value;

    private Task<Result<InvitationResponse>> InviteAsync(string email = "bob@test.test") =>
        app.Sender().SendAsync(new InviteUserCommand("Bob", "Analyst", email, UserRole.Editor, admin.User.Id));

    [Fact]
    public async Task Invitation_email_lets_the_person_choose_a_password_and_sign_in()
    {
        var invite = await InviteAsync();

        Assert.True(invite.Value.EmailSent);
        Assert.Null(invite.Value.Link);
        Assert.False(invite.Value.User.PasswordSet);
        var email = Assert.Single(app.Email.Sent);
        Assert.Equal("bob@test.test", email.To);
        Assert.Equal("Ivy Admin invited you to InWiki", email.Subject);
        Assert.Contains("http://localhost:8080/set-password#token=", email.TextBody);

        // Before choosing a password, Bob can't sign in with anything.
        Assert.Equal(ErrorKind.Unauthorized, (await app.Sender().SendAsync(new SignInCommand("bob@test.test", ""))).Error?.Kind);

        var token = TokenFrom(email.TextBody);
        var check = await app.Sender().QueryAsync(new CheckPasswordLinkQuery(token));
        Assert.Equal(("invitation", "Bob"), (check.Value.Purpose, check.Value.Name));

        var set = await app.Sender().SendAsync(new SetPasswordWithLinkCommand(token, "bobs-password"));
        Assert.True(set.Value.User.PasswordSet);
        Assert.Equal("Editor", set.Value.User.Role);
        Assert.True((await app.Sender().SendAsync(new SignInCommand("bob@test.test", "bobs-password"))).IsSuccess);
    }

    [Fact]
    public async Task A_link_works_only_once()
    {
        await InviteAsync();
        var token = TokenFrom(app.Email.Sent[0].TextBody);

        await app.Sender().SendAsync(new SetPasswordWithLinkCommand(token, "bobs-password"));
        var again = await app.Sender().SendAsync(new SetPasswordWithLinkCommand(token, "attacker-password"));

        Assert.Equal(ErrorKind.NotFound, again.Error?.Kind);
        Assert.Equal(ErrorKind.NotFound, (await app.Sender().QueryAsync(new CheckPasswordLinkQuery(token))).Error?.Kind);
        Assert.True((await app.Sender().SendAsync(new SignInCommand("bob@test.test", "bobs-password"))).IsSuccess);
    }

    [Fact]
    public async Task Expired_and_made_up_links_are_refused()
    {
        await InviteAsync();
        var token = TokenFrom(app.Email.Sent[0].TextBody);
        await using (var db = await app.Get<IDbContextFactory<InWikiDbContext>>().CreateDbContextAsync())
        {
            await db.UserTokens.ExecuteUpdateAsync(s => s.SetProperty(t => t.ExpiresAt, DateTime.UtcNow.AddMinutes(-1)));
        }

        Assert.Equal(ErrorKind.NotFound, (await app.Sender().SendAsync(new SetPasswordWithLinkCommand(token, "bobs-password"))).Error?.Kind);
        Assert.Equal(ErrorKind.NotFound, (await app.Sender().QueryAsync(new CheckPasswordLinkQuery("made-up"))).Error?.Kind);
        Assert.Equal(ErrorKind.NotFound, (await app.Sender().QueryAsync(new CheckPasswordLinkQuery(""))).Error?.Kind);
    }

    [Fact]
    public async Task Only_hashes_of_links_are_stored()
    {
        await InviteAsync();
        var token = TokenFrom(app.Email.Sent[0].TextBody);

        await using var db = await app.Get<IDbContextFactory<InWikiDbContext>>().CreateDbContextAsync();
        var stored = await db.UserTokens.SingleAsync();
        Assert.NotEqual(token, stored.TokenHash);
        Assert.Equal(64, stored.TokenHash.Length);
    }

    [Fact]
    public async Task Without_email_the_admin_gets_the_link_to_pass_on()
    {
        app.Email.IsConfigured = false;

        var invite = await InviteAsync();

        Assert.False(invite.Value.EmailSent);
        Assert.Contains("/set-password#token=", invite.Value.Link);
        Assert.Empty(app.Email.Sent);
        Assert.False((await app.Sender().QueryAsync(new GetSetupStatusQuery())).EmailEnabled);
    }

    [Fact]
    public async Task A_failed_email_still_creates_the_user_and_returns_the_link()
    {
        app.Email.Fail = true;

        var invite = await InviteAsync();

        Assert.False(invite.Value.EmailSent);
        Assert.Contains("Mail server said no.", invite.Value.EmailError);
        Assert.NotNull(invite.Value.Link);
        Assert.Contains(await app.Sender().QueryAsync(new ListUsersQuery()), u => u.Email == "bob@test.test");
    }

    [Fact]
    public async Task Resending_an_invitation_cancels_the_old_link()
    {
        var bob = (await InviteAsync()).Value.User;
        var oldToken = TokenFrom(app.Email.Sent[0].TextBody);

        var resent = await app.Sender().SendAsync(new ResendInvitationCommand(bob.Id, admin.User.Id));

        Assert.True(resent.Value.EmailSent);
        Assert.Equal(ErrorKind.NotFound, (await app.Sender().QueryAsync(new CheckPasswordLinkQuery(oldToken))).Error?.Kind);
        Assert.True((await app.Sender().QueryAsync(new CheckPasswordLinkQuery(TokenFrom(app.Email.Sent[1].TextBody)))).IsSuccess);
    }

    [Fact]
    public async Task Cannot_reinvite_someone_who_has_a_password()
    {
        var result = await app.Sender().SendAsync(new ResendInvitationCommand(admin.User.Id, admin.User.Id));

        Assert.Equal(ErrorKind.Conflict, result.Error?.Kind);
    }

    [Fact]
    public async Task Inviting_an_existing_email_is_refused()
    {
        var result = await InviteAsync(" IVY@test.test");

        Assert.Equal(ErrorKind.Conflict, result.Error?.Kind);
        Assert.Empty(app.Email.Sent);
    }

    [Fact]
    public async Task Forgot_password_queues_a_reset_email_and_changes_the_security_stamp()
    {
        var queue = app.Get<EmailQueue>();

        Assert.True((await app.Sender().SendAsync(new RequestPasswordResetCommand(" IVY@test.test"))).IsSuccess);
        Assert.True(queue.TryTake(out var email));
        Assert.Equal("Reset your InWiki password", email!.Subject);

        var check = await app.Sender().QueryAsync(new CheckPasswordLinkQuery(TokenFrom(email.TextBody)));
        Assert.Equal("reset", check.Value.Purpose);

        var reset = await app.Sender().SendAsync(new SetPasswordWithLinkCommand(TokenFrom(email.TextBody), "brand-new-pass"));
        Assert.NotEqual(admin.SecurityStamp, reset.Value.SecurityStamp);
        Assert.Equal(reset.Value.SecurityStamp, (await app.Sender().QueryAsync(new GetSessionQuery(admin.User.Id)))!.SecurityStamp);
        Assert.Equal(ErrorKind.Unauthorized, (await app.Sender().SendAsync(new SignInCommand("ivy@test.test", "password-1"))).Error?.Kind);
    }

    [Fact]
    public async Task Forgot_password_answers_the_same_for_unknown_emails_and_sends_nothing()
    {
        var queue = app.Get<EmailQueue>();

        Assert.True((await app.Sender().SendAsync(new RequestPasswordResetCommand("nobody@test.test"))).IsSuccess);
        Assert.False(queue.TryTake(out _));
    }

    [Fact]
    public async Task Forgot_password_sends_at_most_one_email_a_minute()
    {
        var queue = app.Get<EmailQueue>();

        await app.Sender().SendAsync(new RequestPasswordResetCommand("ivy@test.test"));
        await app.Sender().SendAsync(new RequestPasswordResetCommand("ivy@test.test"));

        Assert.True(queue.TryTake(out _));
        Assert.False(queue.TryTake(out _));
    }

    [Fact]
    public async Task Changing_your_password_changes_the_security_stamp()
    {
        var changed = await app.Sender().SendAsync(new ChangeOwnPasswordCommand(admin.User.Id, "password-1", "password-2"));

        Assert.NotEqual(admin.SecurityStamp, changed.Value.SecurityStamp);
    }

    [Fact]
    public async Task Admin_password_reset_cancels_open_links()
    {
        var bob = (await InviteAsync()).Value.User;
        var token = TokenFrom(app.Email.Sent[0].TextBody);

        await app.Sender().SendAsync(new ResetPasswordCommand(bob.Id, "set-by-admin"));

        Assert.Equal(ErrorKind.NotFound, (await app.Sender().QueryAsync(new CheckPasswordLinkQuery(token))).Error?.Kind);
        Assert.True((await app.Sender().QueryAsync(new GetUserQuery(bob.Id))).Value.PasswordSet);
    }

    [Fact]
    public async Task Removing_a_user_removes_their_links()
    {
        var bob = (await InviteAsync()).Value.User;

        await app.Sender().SendAsync(new DeleteUserCommand(bob.Id, admin.User.Id));

        await using var db = await app.Get<IDbContextFactory<InWikiDbContext>>().CreateDbContextAsync();
        Assert.Equal(0, await db.UserTokens.CountAsync());
    }
}
