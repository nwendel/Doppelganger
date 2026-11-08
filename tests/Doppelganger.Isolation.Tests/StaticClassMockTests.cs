using Doppelganger;
using Doppelganger.Isolation.Target;

[assembly: StaticMock(typeof(File))]
[assembly: StaticMock(typeof(Path))]
[assembly: StaticMock(typeof(AppSettings))]

namespace Doppelganger.Isolation.Tests;

public class StaticClassMockTests
{
    // A folder that doesn't exist, so a file call that isn't mocked fails
    private static readonly string _folder = Path.Combine(Path.GetTempPath(), "doppelganger-" + Guid.NewGuid().ToString("N"));

    private static string InFolder(string name) => Path.Combine(_folder, name);

    [Fact]
    public void Mocks_a_static_method_of_a_static_class_until_disposed()
    {
        var service = new TemplateService(_folder);

        using (var file = new FileMock())
        {
            file.Setup(s => s.ReadAllText(Any<string>()).Returns("Invoice {id}"));

            Assert.Equal("Invoice {id}", service.Load("invoice.tpl"));
            file.Verify(s => s.ReadAllText(InFolder("invoice.tpl")), Times.Once);
        }

        Assert.Throws<DirectoryNotFoundException>(() => service.Load("invoice.tpl"));
    }

    [Fact]
    public void Void_statics_do_nothing_once_set_up_and_run_typed_callbacks()
    {
        var archived = new List<string>();
        using var settings = new AppSettingsMock();
        using var file = new FileMock();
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
    public void Throws_from_a_static()
    {
        using var file = new FileMock();
        file.Setup(s => s.Delete(Any<string>()).Throws<IOException>());

        Assert.Throws<IOException>(() => new TemplateService(_folder).Remove("locked.txt"));
    }

    [Fact]
    public async Task Returns_the_result_of_async_statics()
    {
        using var file = new FileMock();
        file.Setup(s => s.ReadAllTextAsync(Any<string>(), Any<CancellationToken>()).Returns("{}"));

        Assert.Equal("{}", await new TemplateService(_folder).LoadAsync("settings.json"));
    }

    [Fact]
    public void Computes_responses_from_the_arguments()
    {
        using var path = new PathMock();
        using var file = new FileMock();
        path.Setup(s => s.Combine(Any<string>(), Any<string>()).ReturnsUsing((folder, name) => $"{folder}|{name}"));
        file.Setup(s => s.ReadAllText(Any<string>()).ReturnsUsing(name => name));

        Assert.Equal($"{_folder}|a.txt", new TemplateService(_folder).Load("a.txt"));
    }

    [Fact]
    public void Mocks_extension_methods_with_their_receiver_as_the_first_argument()
    {
        using var settings = new AppSettingsMock();
        settings.Setup(s => s.Shout(Any<string>()).Returns("LOUD"));

        Assert.Equal("LOUD", new TemplateService(_folder).Title("quiet"));
        settings.Verify(s => s.Shout("quiet"), Times.Once);
    }

    [Fact]
    public void Verifies_a_static_without_a_setup_whose_real_code_runs()
    {
        using var file = new FileMock();

        Assert.False(new TemplateService(_folder).Exists("missing.txt"));

        // Exists is named only by this Verify, after the call: the mock recorded it from its creation
        file.Verify(s => s.Exists(InFolder("missing.txt")), Times.Once);
    }

    [Fact]
    public void Throws_for_unmatched_arguments_when_strict()
    {
        using var file = new FileMock(MockBehavior.Strict);
        file.Setup(s => s.ReadAllText(InFolder("a.txt")).Returns("a"));

        Assert.Equal("a", new TemplateService(_folder).Load("a.txt"));
        Assert.Throws<MockException>(() => new TemplateService(_folder).Load("b.txt"));
    }

    [Fact]
    public void Verify_no_other_calls_covers_the_statics_the_mock_named()
    {
        using var file = new FileMock();
        file.Setup(s => s.ReadAllText(Any<string>()).Returns("t"));

        // Exists is named by another test's Verify, so this mock records it too, but its own lambdas never name it
        new TemplateService(_folder).Load("a.txt");
        new TemplateService(_folder).Exists("a.txt");

        file.Verify(s => s.ReadAllText(Any<string>()), Times.Once);
        file.VerifyNoOtherCalls();
    }
}
