using InWiki.Application.Messaging;
using InWiki.Application.Users;
using InWiki.Application.Users.Commands;
using InWiki.Application.Users.Queries;
using InWiki.Core.Users;

namespace InWiki.Tests;

public sealed class UserHandlerTests : IAsyncLifetime
{
    private readonly ApplicationFixture app = new();
    private string setupCode = "";

    public Task InitializeAsync()
    {
        app.Get<SetupCodeService>().Prepare();
        setupCode = File.ReadAllText(Path.Combine(app.DataPath, "setup-code.txt"));
        return Task.CompletedTask;
    }

    public async Task DisposeAsync() => await app.DisposeAsync();

    private async Task<UserResponse> SetUpAdminAsync()
    {
        var result = await app.Sender().SendAsync(new SetUpFirstAdminCommand(setupCode, "Ivy", "IT Manager", "Ivy@Test.test", "password-1"));
        Assert.True(result.IsSuccess, result.Error?.Message);
        return result.Value.User;
    }

    private async Task<UserResponse> AddAsync(string email, UserRole role = UserRole.Member) =>
        (await app.Sender().SendAsync(new CreateUserCommand("Someone", null, email, role, "password-2"))).Value;

    [Fact]
    public async Task Setup_needs_the_right_code_and_works_once()
    {
        var wrong = await app.Sender().SendAsync(new SetUpFirstAdminCommand("AAAA-BBBB-CCCC", "Ivy", null, "ivy@test.test", "password-1"));
        Assert.Equal(ErrorKind.Unauthorized, wrong.Error?.Kind);
        Assert.True((await app.Sender().QueryAsync(new GetSetupStatusQuery())).SetupRequired);

        var admin = await SetUpAdminAsync();
        Assert.Equal("Admin", admin.Role);
        Assert.True(admin.PasswordSet);
        Assert.Equal("ivy@test.test", admin.Email);
        Assert.True(admin.CanManageUsers);
        Assert.False((await app.Sender().QueryAsync(new GetSetupStatusQuery())).SetupRequired);

        var again = await app.Sender().SendAsync(new SetUpFirstAdminCommand(setupCode, "Eve", null, "eve@test.test", "password-1"));
        Assert.Equal(ErrorKind.Conflict, again.Error?.Kind);
    }

    [Fact]
    public async Task Invalid_input_is_stopped_before_the_handler()
    {
        var result = await app.Sender().SendAsync(new CreateUserCommand("Bob", null, "bob@test.test", UserRole.Member, "short"));

        Assert.Equal(ErrorKind.Validation, result.Error?.Kind);
        Assert.Contains("at least 8", result.Error!.Message);
        Assert.Empty(await app.Sender().QueryAsync(new ListUsersQuery()));
    }

    [Fact]
    public async Task Email_must_be_unique_ignoring_case()
    {
        await AddAsync("bob@test.test");

        var duplicate = await app.Sender().SendAsync(new CreateUserCommand("Bob 2", null, " BOB@test.test ", UserRole.Editor, "password-3"));

        Assert.Equal(ErrorKind.Conflict, duplicate.Error?.Kind);
    }

    [Fact]
    public async Task Sign_in_checks_the_password()
    {
        await SetUpAdminAsync();

        var wrong = await app.Sender().SendAsync(new SignInCommand("ivy@test.test", "wrong-password"));
        var unknown = await app.Sender().SendAsync(new SignInCommand("nobody@test.test", "password-1"));
        var right = await app.Sender().SendAsync(new SignInCommand(" IVY@test.test", "password-1"));

        Assert.Equal(ErrorKind.Unauthorized, wrong.Error?.Kind);
        Assert.Equal(wrong.Error?.Message, unknown.Error?.Message);
        Assert.Equal("Ivy", right.Value.User.Name);
    }

    [Fact]
    public async Task Admin_can_edit_own_job_title_but_not_own_role()
    {
        var admin = await SetUpAdminAsync();

        var demote = await app.Sender().SendAsync(new UpdateUserCommand(admin.Id, UserRole.Member, "IT Manager", admin.Id));
        var retitle = await app.Sender().SendAsync(new UpdateUserCommand(admin.Id, UserRole.Admin, "  Head of IT ", admin.Id));

        Assert.Equal(ErrorKind.Validation, demote.Error?.Kind);
        Assert.Equal("Head of IT", retitle.Value.JobTitle);
        Assert.Equal("Admin", retitle.Value.Role);
    }

    [Fact]
    public async Task Admin_can_change_someone_elses_role()
    {
        var admin = await SetUpAdminAsync();
        var bob = await AddAsync("bob@test.test");

        var result = await app.Sender().SendAsync(new UpdateUserCommand(bob.Id, UserRole.Editor, null, admin.Id));

        Assert.True(result.Value.CanManageDocuments);
        Assert.False(result.Value.CanManageUsers);
        Assert.Equal("Editor", (await app.Sender().QueryAsync(new GetUserQuery(bob.Id))).Value.Role);
    }

    [Fact]
    public async Task Admin_cannot_delete_themselves()
    {
        var admin = await SetUpAdminAsync();
        var bob = await AddAsync("bob@test.test");

        var self = await app.Sender().SendAsync(new DeleteUserCommand(admin.Id, admin.Id));
        var other = await app.Sender().SendAsync(new DeleteUserCommand(bob.Id, admin.Id));
        var gone = await app.Sender().SendAsync(new DeleteUserCommand(bob.Id, admin.Id));

        Assert.Equal(ErrorKind.Validation, self.Error?.Kind);
        Assert.True(other.IsSuccess);
        Assert.Equal(ErrorKind.NotFound, gone.Error?.Kind);
        Assert.Equal(ErrorKind.NotFound, (await app.Sender().QueryAsync(new GetUserQuery(bob.Id))).Error?.Kind);
    }

    [Fact]
    public async Task Wrong_current_password_is_a_validation_error_not_a_sign_out()
    {
        var admin = await SetUpAdminAsync();

        var wrong = await app.Sender().SendAsync(new ChangeOwnPasswordCommand(admin.Id, "not-it", "new-password-1"));
        var right = await app.Sender().SendAsync(new ChangeOwnPasswordCommand(admin.Id, "password-1", "new-password-1"));

        // The Angular app signs out on 401, so this must stay a 400.
        Assert.Equal(ErrorKind.Validation, wrong.Error?.Kind);
        Assert.True(right.IsSuccess);
        Assert.True((await app.Sender().SendAsync(new SignInCommand("ivy@test.test", "new-password-1"))).IsSuccess);
    }

    [Fact]
    public async Task Users_are_listed_by_name()
    {
        await SetUpAdminAsync();
        await app.Sender().SendAsync(new CreateUserCommand("Adam", null, "adam@test.test", UserRole.Member, "password-2"));

        var users = await app.Sender().QueryAsync(new ListUsersQuery());

        Assert.Equal(["Adam", "Ivy"], users.Select(u => u.Name));
    }
}
