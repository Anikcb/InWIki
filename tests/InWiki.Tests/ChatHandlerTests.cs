using InWiki.Application.Chat;
using InWiki.Application.Chat.Commands;
using InWiki.Application.Chat.Queries;
using InWiki.Application.Messaging;
using InWiki.Application.Users;
using InWiki.Application.Users.Commands;
using InWiki.Core.Users;

namespace InWiki.Tests;

public sealed class ChatHandlerTests : IAsyncLifetime
{
    private readonly ApplicationFixture app = new();
    private Guid ivy;
    private Guid bob;

    public async Task InitializeAsync()
    {
        app.Get<SetupCodeService>().Prepare();
        var code = File.ReadAllText(Path.Combine(app.DataPath, "setup-code.txt"));
        ivy = (await app.Sender().SendAsync(new SetUpFirstAdminCommand(code, "Ivy", null, "ivy@test.test", "password-1"))).Value.User.Id;
        bob = (await app.Sender().SendAsync(new CreateUserCommand("Bob", null, "bob@test.test", UserRole.Member, "password-2"))).Value.Id;
    }

    public async Task DisposeAsync() => await app.DisposeAsync();

    private static readonly SourceResponse Source = new(1, Guid.NewGuid(), "handbook.pdf", 3, 0, "Ten sick days.", 0.8f);

    private async Task<Guid> ChatAsync(Guid user, string question, string answer, Guid? conversation = null, string? error = null)
    {
        var started = (await app.Sender().SendAsync(new StartChatTurnCommand(user, conversation, question))).Value;
        await app.Sender().SendAsync(new SaveAnswerCommand(user, started.ConversationId, answer, [Source], [1], error));
        return started.ConversationId;
    }

    [Fact]
    public async Task First_question_starts_a_chat_named_after_it()
    {
        var started = await app.Sender().SendAsync(new StartChatTurnCommand(ivy, null, "  How many   sick days do we get?  "));

        Assert.Equal("How many sick days do we get?", started.Value.Title);
        Assert.Empty(started.Value.History);
    }

    [Fact]
    public async Task Long_questions_get_a_short_title()
    {
        var started = await app.Sender().SendAsync(new StartChatTurnCommand(ivy, null, new string('a', 300)));

        Assert.Equal(60, started.Value.Title.Length);
        Assert.EndsWith("…", started.Value.Title);
    }

    [Fact]
    public async Task A_chat_keeps_its_messages_sources_and_citations()
    {
        var id = await ChatAsync(ivy, "Sick days?", "Ten [1].");
        await ChatAsync(ivy, "And holidays?", "Twenty [1].", id);

        var chat = (await app.Sender().QueryAsync(new GetConversationQuery(ivy, id))).Value;

        Assert.Equal(["Sick days?", "Ten [1].", "And holidays?", "Twenty [1]."], chat.Messages.Select(m => m.Text));
        Assert.Equal([true, false, true, false], chat.Messages.Select(m => m.FromUser));
        var answer = chat.Messages[1];
        Assert.Equal("handbook.pdf", Assert.Single(answer.Sources).FileName);
        Assert.Equal([1], answer.Cited);
        Assert.Empty(chat.Messages[0].Sources);
    }

    [Fact]
    public async Task Without_sources_a_saved_chat_shows_answers_only()
    {
        // For example, saved while the user was an Editor, then opened after they became a Member.
        var id = await ChatAsync(ivy, "Sick days?", "Ten [1], or twelve after five years [1, 2].");

        var chat = (await app.Sender().QueryAsync(new GetConversationQuery(ivy, id, ShowSources: false))).Value;

        var answer = chat.Messages[1];
        Assert.Equal("Ten, or twelve after five years.", answer.Text);
        Assert.Empty(answer.Sources);
        Assert.Empty(answer.Cited);
        Assert.Equal("Sick days?", chat.Messages[0].Text);
    }

    [Fact]
    public async Task Follow_ups_get_the_earlier_messages_without_failed_answers()
    {
        var id = await ChatAsync(ivy, "Sick days?", "Ten [1].");
        await ChatAsync(ivy, "Broken?", "", id, error: "Model failed.");

        var next = await app.Sender().SendAsync(new StartChatTurnCommand(ivy, id, "And holidays?"));

        Assert.Equal(id, next.Value.ConversationId);
        Assert.Equal(["Sick days?", "Ten [1].", "Broken?"], next.Value.History.Select(t => t.Text));
    }

    [Fact]
    public async Task Nobody_can_read_or_continue_someone_elses_chat()
    {
        var id = await ChatAsync(ivy, "Salary bands?", "Secret [1].");

        Assert.Equal(ErrorKind.NotFound, (await app.Sender().QueryAsync(new GetConversationQuery(bob, id))).Error?.Kind);
        Assert.Equal(ErrorKind.NotFound, (await app.Sender().SendAsync(new StartChatTurnCommand(bob, id, "More?"))).Error?.Kind);
        Assert.Equal(ErrorKind.NotFound, (await app.Sender().SendAsync(new SaveAnswerCommand(bob, id, "x", [], [], null))).Error?.Kind);
        Assert.Equal(ErrorKind.NotFound, (await app.Sender().SendAsync(new RenameConversationCommand(bob, id, "Mine"))).Error?.Kind);
        Assert.Equal(ErrorKind.NotFound, (await app.Sender().SendAsync(new DeleteConversationCommand(bob, id))).Error?.Kind);
        Assert.Empty(await app.Sender().QueryAsync(new ListConversationsQuery(bob)));
        Assert.Equal(2, (await app.Sender().QueryAsync(new GetConversationQuery(ivy, id))).Value.Messages.Count);
    }

    [Fact]
    public async Task Chats_are_listed_most_recent_first()
    {
        var first = await ChatAsync(ivy, "First?", "One.");
        var second = await ChatAsync(ivy, "Second?", "Two.");
        await ChatAsync(ivy, "Back to the first", "Again.", first);

        var list = await app.Sender().QueryAsync(new ListConversationsQuery(ivy));

        Assert.Equal([first, second], list.Select(c => c.Id));
    }

    [Fact]
    public async Task A_chat_can_be_renamed_and_deleted()
    {
        var id = await ChatAsync(ivy, "Sick days?", "Ten.");

        var renamed = await app.Sender().SendAsync(new RenameConversationCommand(ivy, id, "  Leave questions "));
        var empty = await app.Sender().SendAsync(new RenameConversationCommand(ivy, id, " "));
        var deleted = await app.Sender().SendAsync(new DeleteConversationCommand(ivy, id));

        Assert.Equal("Leave questions", renamed.Value.Title);
        Assert.Equal(ErrorKind.Validation, empty.Error?.Kind);
        Assert.True(deleted.IsSuccess);
        Assert.Equal(ErrorKind.NotFound, (await app.Sender().QueryAsync(new GetConversationQuery(ivy, id))).Error?.Kind);
    }

    [Fact]
    public async Task Empty_and_very_long_questions_are_refused()
    {
        Assert.Equal(ErrorKind.Validation, (await app.Sender().SendAsync(new StartChatTurnCommand(ivy, null, "  "))).Error?.Kind);
        Assert.Equal(ErrorKind.Validation, (await app.Sender().SendAsync(new StartChatTurnCommand(ivy, null, new string('a', 2001)))).Error?.Kind);
        Assert.Empty(await app.Sender().QueryAsync(new ListConversationsQuery(ivy)));
    }

    [Fact]
    public async Task Removing_a_user_removes_their_chats()
    {
        var id = await ChatAsync(bob, "My question", "An answer.");

        await app.Sender().SendAsync(new DeleteUserCommand(bob, ivy));

        Assert.Equal(ErrorKind.NotFound, (await app.Sender().QueryAsync(new GetConversationQuery(bob, id))).Error?.Kind);
    }
}
