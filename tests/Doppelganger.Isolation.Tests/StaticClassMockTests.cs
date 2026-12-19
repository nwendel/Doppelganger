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
            file.Verify(s => s.ReadAllText(InFolder("invoice.tpl")), t => t.Once);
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
        file.Verify(s => s.WriteAllText(InFolder("42.txt"), "Invoice 42"), t => t.Once);
        settings.Verify(s => s.LastInvoiceId.Set(42), t => t.Once);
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
    public void ExtensionMethod_StaticClassMock_RunsRealCode()
    {
        using var settings = new AppSettingsStaticMock();

        Assert.Throws<InvalidOperationException>(() => new TemplateService(_folder).Title("quiet"));
    }

    [Fact]
    public void ExtensionBlock_StaticClassMock_RunsRealCode()
    {
        using var settings = new AppSettingsStaticMock();
        var service = new TemplateService(_folder);

        Assert.Throws<InvalidOperationException>(() => service.Subtitle("quiet"));
        Assert.Throws<InvalidOperationException>(() => service.Footer("quiet"));
    }

    [Fact]
    public void Static_WithoutSetup_ReturnsTheDefaultAndIsRecorded()
    {
        using var file = new FileStaticMock();

        Assert.False(new TemplateService(_folder).Exists("missing.txt"));

        file.Verify(s => s.Exists(InFolder("missing.txt")), t => t.Once);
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
    public void VerifyNoOtherCalls_StaticWithoutSetup_IsCovered()
    {
        using var file = new FileStaticMock();
        file.Setup(s => s.ReadAllText(Any<string>()).Returns("t"));

        new TemplateService(_folder).Load("a.txt");
        new TemplateService(_folder).Exists("a.txt");
        file.Verify(s => s.ReadAllText(Any<string>()), t => t.Once);

        var exception = Assert.Throws<MockException>(file.VerifyNoOtherCalls);
        Assert.Contains("File.Exists", exception.Message, StringComparison.Ordinal);

        file.Verify(s => s.Exists(Any<string>()), t => t.Once);
        file.VerifyNoOtherCalls();
    }
}
