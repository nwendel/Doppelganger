using Doppelganger;
using Doppelganger.Isolation.Target;

namespace Doppelganger.Isolation.Tests;

public class StaticClassMockTests
{
    // A folder that doesn't exist, so a file call that isn't mocked fails
    private readonly string _folder = Path.Combine(Path.GetTempPath(), "doppelganger-" + Guid.NewGuid().ToString("N"));

    private string InFolder(string name) => Path.Combine(_folder, name);

    [Fact]
    public void Setup_StaticMethod_AppliesUntilDisposed()
    {
        var service = new TemplateService(_folder);

        using (var file = new FileStaticMock())
        {
            file.Setup(s => s.ReadAllText(Any<string>()).Returns("Invoice {id}"));

            Assert.Equal("Invoice {id}", service.Load("invoice.tpl"));
            file.Verify(s => s.ReadAllText(InFolder("invoice.tpl")), Times.Once);
        }

        Assert.Throws<DirectoryNotFoundException>(() => service.Load("invoice.tpl"));
    }

    [Fact]
    public void Setup_VoidStatic_DoesNothingAndRunsTypedCallbacks()
    {
        var archived = new List<string>();
        using var settings = new AppSettingsStaticMock();
        using var file = new FileStaticMock();
        settings.Setup(s => s.ArchiveInvoices.Returns(true));
        settings.Setup(s => s.LastInvoiceId.Set(Any<int>()));
        file.Setup(s => s.WriteAllText(Any<string>(), Any<string>()).Callback((path, _) => archived.Add(path)));

        new TemplateService(_folder).Archive(42, "Invoice 42");

        Assert.Equal([InFolder("42.txt")], archived);
        file.Verify(s => s.WriteAllText(InFolder("42.txt"), "Invoice 42"), Times.Once);
        settings.Verify(s => s.LastInvoiceId.Set(42), Times.Once);
        Assert.NotEqual(42, AppSettings.LastInvoiceId);
    }

    [Fact]
    public void Throws_Static_Throws()
    {
        using var file = new FileStaticMock();
        file.Setup(s => s.Delete(Any<string>()).Throws<IOException>());

        Assert.Throws<IOException>(() => new TemplateService(_folder).Remove("locked.txt"));
    }

    [Fact]
    public async Task Returns_AsyncStatic_ReturnsTheResult()
    {
        using var file = new FileStaticMock();
        file.Setup(s => s.ReadAllTextAsync(Any<string>(), Any<CancellationToken>()).Returns("{}"));

        Assert.Equal("{}", await new TemplateService(_folder).LoadAsync("settings.json"));
    }

    [Fact]
    public void ReturnsUsing_Static_ComputesFromTheArguments()
    {
        using var path = new PathStaticMock();
        using var file = new FileStaticMock();
        path.Setup(s => s.Combine(Any<string>(), Any<string>()).ReturnsUsing((folder, name) => $"{folder}|{name}"));
        file.Setup(s => s.ReadAllText(Any<string>()).ReturnsUsing(name => name));

        Assert.Equal($"{_folder}|a.txt", new TemplateService(_folder).Load("a.txt"));
    }

    [Fact]
    public void Setup_ExtensionMethod_TakesReceiverAsFirstArgument()
    {
        using var settings = new AppSettingsStaticMock();
        settings.Setup(s => s.Shout(Any<string>()).Returns("LOUD"));

        Assert.Equal("LOUD", new TemplateService(_folder).Title("quiet"));
        settings.Verify(s => s.Shout("quiet"), Times.Once);
    }

    [Fact]
    public void Verify_StaticThatRanItsRealCode_Throws()
    {
        using var file = new FileStaticMock();

        Assert.False(new TemplateService(_folder).Exists("missing.txt"));

        // Exists had no setup, so the real one answered: there's no mocked call to verify
        var exception = Assert.Throws<MockException>(() => file.Verify(s => s.Exists(InFolder("missing.txt")), Times.Once));
        Assert.Contains("ran its real code once", exception.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void Strict_UnmatchedArguments_Throws()
    {
        using var file = new FileStaticMock(MockBehavior.Strict);
        file.Setup(s => s.ReadAllText(InFolder("a.txt")).Returns("a"));

        Assert.Equal("a", new TemplateService(_folder).Load("a.txt"));
        Assert.Throws<MockException>(() => new TemplateService(_folder).Load("b.txt"));
    }

    [Fact]
    public void VerifyNoOtherCalls_NamedStatics_AreCovered()
    {
        using var file = new FileStaticMock();
        file.Setup(s => s.ReadAllText(Any<string>()).Returns("t"));

        // Exists is named by another test's Verify, so this mock records it too, but its own lambdas never name it
        new TemplateService(_folder).Load("a.txt");
        new TemplateService(_folder).Exists("a.txt");

        file.Verify(s => s.ReadAllText(Any<string>()), Times.Once);
        file.VerifyNoOtherCalls();
    }
}
