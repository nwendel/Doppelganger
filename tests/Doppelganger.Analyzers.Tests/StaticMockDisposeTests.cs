namespace Doppelganger.Analyzers.Tests;

public class StaticMockDisposeTests
{
    // FileStaticMock is generated in System.IO
    private const string _usings = "using System.IO;";

    [Theory]
    [InlineData("using var clock = new StaticMock<DateTime>();")]
    [InlineData("using (var clock = new StaticMock<DateTime>()) { }")]
    [InlineData("using (new StaticMock<DateTime>()) { }")]
    [InlineData("var clock = new StaticMock<DateTime>(); clock.Dispose();")]
    [InlineData("var clock = new StaticMock<DateTime>(); try { } finally { clock.Dispose(); }")]
    [InlineData("var clock = new StaticMock<DateTime>(); using (clock) { }")]
    [InlineData("var clock = new StaticMock<DateTime>(); Helpers.Keep(clock);")]
    [InlineData("Helpers.Keep(new StaticMock<DateTime>());")]
    [InlineData("using var file = new FileStaticMock();")]
    [InlineData("var file = new FileStaticMock(); file.Dispose();")]
    public async Task Analyze_DisposedOrHandedOn_ReportsNothing(string body)
        => Assert.Empty(await AnalyzerRunner.RunAsync(body, _usings, "public static class Helpers { public static void Keep(IDisposable mock) { } }"));

    [Theory]
    [InlineData("var clock = new StaticMock<DateTime>();")]
    [InlineData("var clock = new StaticMock<DateTime>(); clock.Setup(s => s.Now.Returns(DateTime.MinValue));")]
    [InlineData("new StaticMock<DateTime>();")]
    [InlineData("var file = new FileStaticMock();")]
    [InlineData("StaticMock<DateTime> clock = new(MockBehavior.Strict);")]
    public async Task Analyze_NeverDisposed_ReportsDoppel005(string body)
        => Assert.Equal(["DOPPEL005"], await AnalyzerRunner.RunAsync(body, _usings));

    [Fact]
    public async Task Analyze_FieldOfDisposableTestClass_ReportsNothing()
    {
        const string declarations = """
            public sealed class ClockTests : IDisposable
            {
                private readonly StaticMock<DateTime> _clock = new();
                private readonly FileStaticMock _file;

                public ClockTests() => _file = new FileStaticMock();

                public void Dispose()
                {
                    _clock.Dispose();
                    _file.Dispose();
                }
            }
            """;

        Assert.Empty(await AnalyzerRunner.RunAsync(string.Empty, _usings, declarations));
    }

    [Fact]
    public async Task Analyze_FieldOfIAsyncLifetimeClass_ReportsNothing()
    {
        const string declarations = """
            public sealed class ClockTests : Xunit.IAsyncLifetime
            {
                private StaticMock<DateTime>? _clock;

                public System.Threading.Tasks.ValueTask InitializeAsync()
                {
                    _clock = new StaticMock<DateTime>();
                    return System.Threading.Tasks.ValueTask.CompletedTask;
                }

                public System.Threading.Tasks.ValueTask DisposeAsync()
                {
                    _clock?.Dispose();
                    return System.Threading.Tasks.ValueTask.CompletedTask;
                }
            }
            """;

        Assert.Empty(await AnalyzerRunner.RunAsync(string.Empty, _usings, declarations));
    }

    [Fact]
    public async Task Analyze_CreatedInAsyncInitializeAsyncAndKeptInField_ReportsDoppel006()
    {
        const string declarations = """
            public sealed class ClockTests : Xunit.IAsyncLifetime
            {
                private StaticMock<DateTime>? _clock;

                public async System.Threading.Tasks.ValueTask InitializeAsync()
                {
                    await System.Threading.Tasks.Task.Yield();
                    _clock = new StaticMock<DateTime>();
                }

                public System.Threading.Tasks.ValueTask DisposeAsync()
                {
                    _clock?.Dispose();
                    return System.Threading.Tasks.ValueTask.CompletedTask;
                }
            }
            """;

        Assert.Equal(["DOPPEL006"], await AnalyzerRunner.RunAsync(string.Empty, _usings, declarations));
    }

    [Theory]
    [InlineData("static async System.Threading.Tasks.Task<StaticMock<DateTime>> Create() { await System.Threading.Tasks.Task.Yield(); return new StaticMock<DateTime>(); }")]
    [InlineData("static async System.Threading.Tasks.Task<StaticMock<DateTime>> Create() { var clock = new StaticMock<DateTime>(); await System.Threading.Tasks.Task.Yield(); return clock; }")]
    public async Task Analyze_CreatedInAsyncMethodAndReturned_ReportsDoppel006(string body)
        => Assert.Equal(["DOPPEL006"], await AnalyzerRunner.RunAsync(body, _usings));

    [Theory]
    [InlineData("static async System.Threading.Tasks.Task Test() { using var clock = new StaticMock<DateTime>(); await System.Threading.Tasks.Task.Yield(); }")]
    [InlineData("System.Func<System.Threading.Tasks.Task> test = async () => { using var file = new FileStaticMock(); await System.Threading.Tasks.Task.Yield(); };")]
    public async Task Analyze_UsedOnlyInsideAsyncMethod_ReportsNothing(string body)
        => Assert.Empty(await AnalyzerRunner.RunAsync(body, _usings));

    [Fact]
    public async Task Analyze_FieldOfNonDisposableClass_ReportsDoppel005()
    {
        const string declarations = """
            public sealed class ClockTests
            {
                private readonly StaticMock<DateTime> _clock = new();
            }
            """;

        Assert.Equal(["DOPPEL005"], await AnalyzerRunner.RunAsync(string.Empty, _usings, declarations));
    }
}
