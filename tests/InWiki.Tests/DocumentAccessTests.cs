using System.Text;
using InWiki.Application.Documents.Commands;
using InWiki.Application.Documents.Queries;
using InWiki.Application.Messaging;
using InWiki.Application.Users.Commands;
using InWiki.Core.Documents;
using InWiki.Core.Retrieval;
using InWiki.Core.Users;
using Microsoft.EntityFrameworkCore;

namespace InWiki.Tests;

/// <summary>Who can get answers from which document: the rules, the Qdrant filter, and changing it.</summary>
public class DocumentAccessTests : IAsyncLifetime
{
    private readonly ApplicationFixture app = new();
    private Guid rahim;
    private Guid sara;

    public async Task InitializeAsync()
    {
        rahim = (await app.Sender().SendAsync(new CreateUserCommand("Rahim Uddin", null, "rahim@test.test", UserRole.Member, "password-1"))).Value.Id;
        sara = (await app.Sender().SendAsync(new CreateUserCommand("Sara Khan", "HR", "sara@test.test", UserRole.Admin, "password-2"))).Value.Id;
    }

    public async Task DisposeAsync() => await app.DisposeAsync();

    // --- Who may use what ---

    [Fact]
    public void Members_get_documents_for_everyone_and_their_own_only()
    {
        var member = new SearchScope(rahim, IncludeManagerDocuments: false);

        Assert.True(member.Allows(DocumentAccess.Everyone));
        Assert.False(member.Allows(new DocumentAccess(DocumentVisibility.Managers, null)));
        Assert.True(member.Allows(new DocumentAccess(DocumentVisibility.Person, rahim)));
        Assert.False(member.Allows(new DocumentAccess(DocumentVisibility.Person, sara)));
    }

    [Fact]
    public void Admins_get_manager_documents_but_not_someone_elses_personal_file()
    {
        var admin = new SearchScope(sara, IncludeManagerDocuments: true);

        Assert.True(admin.Allows(DocumentAccess.Everyone));
        Assert.True(admin.Allows(new DocumentAccess(DocumentVisibility.Managers, null)));
        Assert.True(admin.Allows(new DocumentAccess(DocumentVisibility.Person, sara)));
        // "What is my salary?" from an Admin must not find Rahim's letter.
        Assert.False(admin.Allows(new DocumentAccess(DocumentVisibility.Person, rahim)));
        Assert.False(admin.Allows(new DocumentAccess(DocumentVisibility.Person, null)));
    }

    // --- The filter sent to Qdrant ---

    [Fact]
    public void A_members_search_filter_has_no_manager_documents()
    {
        var filter = QdrantVectorStore.FilterFor(new SearchScope(rahim, IncludeManagerDocuments: false)).ToString();

        Assert.Contains("\"everyone\"", filter);
        Assert.DoesNotContain("\"managers\"", filter);
        Assert.Contains("\"person\"", filter);
        Assert.Contains(rahim.ToString(), filter);
        Assert.DoesNotContain(sara.ToString(), filter);
    }

    [Fact]
    public void An_admins_search_filter_adds_manager_documents()
    {
        var filter = QdrantVectorStore.FilterFor(new SearchScope(sara, IncludeManagerDocuments: true)).ToString();

        Assert.Contains("\"managers\"", filter);
        Assert.Contains(sara.ToString(), filter);
        Assert.DoesNotContain(rahim.ToString(), filter);
    }

    [Fact]
    public void Only_personal_documents_name_a_person_in_their_labels()
    {
        var personal = QdrantVectorStore.AccessPayload(new DocumentAccess(DocumentVisibility.Person, rahim));
        var managers = QdrantVectorStore.AccessPayload(new DocumentAccess(DocumentVisibility.Managers, null));

        Assert.Equal("person", personal[QdrantVectorStore.VisibilityKey].StringValue);
        Assert.Equal(rahim.ToString(), personal[QdrantVectorStore.PersonKey].StringValue);
        Assert.Equal("managers", managers[QdrantVectorStore.VisibilityKey].StringValue);
        Assert.Equal("", managers[QdrantVectorStore.PersonKey].StringValue);
    }

    // --- Uploading ---

    [Fact]
    public async Task An_upload_saves_who_can_use_it()
    {
        var id = await UploadAsync(new DocumentAccess(DocumentVisibility.Person, rahim));

        var doc = Assert.Single(await app.Sender().QueryAsync(new ListDocumentsQuery()), d => d.Id == id);
        Assert.Equal("Person", doc.Visibility);
        Assert.Equal(rahim, doc.PersonId);
        Assert.Equal("Rahim Uddin", doc.PersonName);
    }

    [Fact]
    public async Task A_personal_upload_needs_a_real_person()
    {
        var noPerson = await TryUploadAsync(new DocumentAccess(DocumentVisibility.Person, null));
        var unknown = await TryUploadAsync(new DocumentAccess(DocumentVisibility.Person, Guid.NewGuid()));
        var personOnShared = await TryUploadAsync(new DocumentAccess(DocumentVisibility.Everyone, rahim));

        Assert.Equal(ErrorKind.Validation, noPerson.Error?.Kind);
        Assert.Equal(ErrorKind.Validation, unknown.Error?.Kind);
        Assert.Equal(ErrorKind.Validation, personOnShared.Error?.Kind);
        Assert.Empty(await app.Sender().QueryAsync(new ListDocumentsQuery()));
    }

    // --- Changing it ---

    [Fact]
    public async Task Changing_access_updates_the_document_and_its_passages()
    {
        var id = await UploadAsync(DocumentAccess.Everyone);
        var restricted = new DocumentAccess(DocumentVisibility.Managers, null);

        var result = await app.Sender().SendAsync(new ChangeDocumentAccessCommand(id, restricted));

        Assert.True(result.IsSuccess);
        Assert.Equal(restricted, app.AccessIndex.Labels[id]);
        Assert.Equal("Managers", (await app.Sender().QueryAsync(new ListDocumentsQuery())).Single().Visibility);
    }

    [Fact]
    public async Task If_the_passages_cannot_be_relabelled_nothing_changes()
    {
        var id = await UploadAsync(new DocumentAccess(DocumentVisibility.Managers, null));
        app.AccessIndex.Fail = true;

        var result = await app.Sender().SendAsync(new ChangeDocumentAccessCommand(id, DocumentAccess.Everyone));

        Assert.Equal(ErrorKind.Conflict, result.Error?.Kind);
        Assert.Equal("Managers", (await app.Sender().QueryAsync(new ListDocumentsQuery())).Single().Visibility);
    }

    [Fact]
    public async Task Changing_access_of_a_missing_document_is_not_found()
    {
        var result = await app.Sender().SendAsync(new ChangeDocumentAccessCommand(Guid.NewGuid(), DocumentAccess.Everyone));

        Assert.Equal(ErrorKind.NotFound, result.Error?.Kind);
    }

    [Fact]
    public async Task Removing_a_person_leaves_their_documents_for_nobody()
    {
        var id = await UploadAsync(new DocumentAccess(DocumentVisibility.Person, rahim));

        Assert.True((await app.Sender().SendAsync(new DeleteUserCommand(rahim, sara))).IsSuccess);

        var doc = (await app.Sender().QueryAsync(new ListDocumentsQuery())).Single(d => d.Id == id);
        Assert.Equal("Person", doc.Visibility);
        Assert.Null(doc.PersonId);
        // Nobody's search matches a personal document without a person.
        Assert.False(new SearchScope(sara, true).Allows(new DocumentAccess(DocumentVisibility.Person, null)));
    }

    [Fact]
    public async Task Everyone_with_an_account_can_be_chosen()
    {
        var people = await app.Sender().QueryAsync(new ListPeopleQuery());

        Assert.Equal(["Rahim Uddin", "Sara Khan"], people.Select(p => p.Name));
    }

    private async Task<Guid> UploadAsync(DocumentAccess access) => (await TryUploadAsync(access)).Value;

    private async Task<Result<Guid>> TryUploadAsync(DocumentAccess access)
    {
        using var content = new MemoryStream(Encoding.UTF8.GetBytes("Salaries 2026"));
        return await app.Sender().SendAsync(new UploadDocumentCommand("salaries.md", content.Length, content, access));
    }
}
