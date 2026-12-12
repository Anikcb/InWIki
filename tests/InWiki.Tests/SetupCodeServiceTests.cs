using InWiki.Application.Users;
using InWiki.Core;
using Microsoft.Extensions.Logging.Abstractions;

namespace InWiki.Tests;

public sealed class SetupCodeServiceTests : IDisposable
{
    private readonly string dataPath = Directory.CreateTempSubdirectory("inwiki-setup-").FullName;

    public void Dispose() => Directory.Delete(dataPath, recursive: true);

    private SetupCodeService Create(string configured = "") =>
        new(new InWikiOptions { SetupCode = configured }, dataPath, NullLogger<SetupCodeService>.Instance);

    private string SavedCode => File.ReadAllText(Path.Combine(dataPath, "setup-code.txt"));

    [Fact]
    public void Generated_code_is_accepted_without_case_or_dashes()
    {
        var service = Create();
        service.Prepare();

        Assert.Matches("^[A-Z2-9]{4}-[A-Z2-9]{4}-[A-Z2-9]{4}$", SavedCode);
        Assert.True(service.IsValid(SavedCode));
        Assert.True(service.IsValid(SavedCode.Replace("-", "").ToLowerInvariant()));
        Assert.False(service.IsValid("AAAA-BBBB-CCCC"));
        Assert.False(service.IsValid(""));
    }

    [Fact]
    public void Code_stays_the_same_after_a_restart()
    {
        Create().Prepare();
        var first = SavedCode;

        var restarted = Create();
        restarted.Prepare();

        Assert.Equal(first, SavedCode);
        Assert.True(restarted.IsValid(first));
    }

    [Fact]
    public void Code_cannot_be_used_after_setup()
    {
        var service = Create();
        service.Prepare();
        var code = SavedCode;

        service.Complete();

        Assert.False(service.IsValid(code));
        Assert.False(File.Exists(Path.Combine(dataPath, "setup-code.txt")));
    }

    [Fact]
    public void Configured_code_is_used_instead_of_a_generated_one()
    {
        var service = Create("my-install-code-2026");
        service.Prepare();

        Assert.True(service.IsValid("MY-INSTALL-CODE-2026"));
        Assert.False(File.Exists(Path.Combine(dataPath, "setup-code.txt")));
    }

    [Fact]
    public void Short_configured_code_is_refused() =>
        Assert.Throws<InvalidOperationException>(() => Create("abc").Prepare());
}
