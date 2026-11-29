using Doppelganger.Isolation.Target;

namespace Doppelganger.Isolation.Tests;

/// <summary>
/// C# 14 static extension members, set up through the static mock of the type they extend. Their declaring classes are
/// in a namespace this file doesn't import: only <see cref="Planner"/>, the code under test, calls them.
/// </summary>
public class StaticExtensionMockTests
{
    private static readonly DateTime _date = new(2026, 11, 28, 0, 0, 0, DateTimeKind.Local);

    // A folder that doesn't exist, so a file call that isn't mocked fails
    private readonly string _folder = Path.Combine(Path.GetTempPath(), "doppelganger-" + Guid.NewGuid().ToString("N"));

    private string InFolder(string name) => Path.Combine(_folder, name);

    [Fact]
    public void SetupExtension_StaticClassMock_ReturnsTheValueUntilDisposed()
    {
        var planner = new Planner(_folder);

        using (var file = new FileStaticMock())
        {
            file.SetupExtension(e => e.ReadAllJson(Any<string>()).Returns("{}"));

            Assert.Equal("{}", planner.Load("settings.json"));
            file.VerifyExtension(e => e.ReadAllJson(InFolder("settings.json")), Times.Once);
        }

        Assert.Throws<DirectoryNotFoundException>(() => planner.Load("settings.json"));
    }

    [Fact]
    public void SetupExtension_StructProperty_ReturnsTheValueUntilDisposed()
    {
        var planner = new Planner(_folder);

        using (var clock = new StaticMock<DateTime>())
        {
            clock.SetupExtension(e => e.Tomorrow.Returns(_date));

            Assert.Equal(_date, planner.NextRun());
            clock.VerifyExtension(e => e.Tomorrow, Times.Once);
        }

        Assert.Equal(DateTime.Today.AddDays(1), planner.NextRun());
    }

    [Fact]
    public void VerifyExtension_StaticExtensionThatRanItsRealCode_Throws()
    {
        var planner = new Planner(_folder);
        using var file = new FileStaticMock();

        Assert.Throws<DirectoryNotFoundException>(() => planner.Load("a.json"));

        var exception = Assert.Throws<MockException>(() => file.VerifyExtension(e => e.ReadAllJson(InFolder("a.json")), Times.Once));
        Assert.Contains("ran its real code once", exception.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void ReturnsUsingAndThrows_StaticExtensions_Apply()
    {
        var planner = new Planner(_folder);
        using var clock = new StaticMock<DateTime>();
        using var rates = new StaticMock<ExchangeRates>();
        clock.SetupExtension(e => e.StartOfMonth(Any<int>(), Any<int>()).ReturnsUsing(static (year, month) => new DateTime(year, month, 15, 0, 0, 0, DateTimeKind.Local)));
        rates.SetupExtension(e => e.Inverse("XXX").Throws<ArgumentException>());

        Assert.Equal(new DateTime(2026, 2, 15, 0, 0, 0, DateTimeKind.Local), planner.MonthStart(2026, 2));
        Assert.Throws<ArgumentException>(() => planner.Inverse("XXX"));
    }

    [Fact]
    public void SetupExtension_ValuesAndMatchers_MixFreely()
    {
        var planner = new Planner(_folder);
        using var clock = new StaticMock<DateTime>();
        clock.SetupExtension(e => e.StartOfMonth(2026, Any<int>()).Returns(_date));

        Assert.Equal(_date, planner.MonthStart(2026, 7));
        Assert.Equal(default, planner.MonthStart(2025, 7));
        clock.VerifyExtension(e => e.StartOfMonth(Any<int>(), 7), Times.Exactly(2));
        clock.VerifyExtension(e => e.StartOfMonth(2025, Any<int>()), Times.Once);
    }

    [Fact]
    public void SetupExtension_Overloads_AreMembersOfTheirOwn()
    {
        var planner = new Planner(_folder);
        using var rates = new StaticMock<ExchangeRates>();
        rates.SetupExtension(e => e.Inverse(Any<string>()).Returns(0.5m));

        Assert.Equal(0.5m, planner.Inverse("USD"));

        // The other overload has no setup, so it runs its real code
        Assert.Throws<InvalidOperationException>(() => planner.Inverse("USD", "SEK"));
        Assert.Throws<MockException>(() => rates.VerifyExtension(e => e.Inverse(Any<string>(), Any<string>()), Times.Once));
        rates.VerifyExtension(e => e.Inverse("SEK"), Times.Never);
    }

    [Fact]
    public void SetupExtension_PropertySetter_IsTakenOverAndVerified()
    {
        var planner = new Planner(_folder);
        using (var clock = new StaticMock<DateTime>())
        {
            clock.SetupExtension(e => e.FirstDay.Returns(DayOfWeek.Sunday));
            clock.SetupExtension(e => e.FirstDay.Set(Any<DayOfWeek>()));

            planner.ChangeFirstDay(DayOfWeek.Saturday);

            Assert.Equal(DayOfWeek.Sunday, planner.FirstDay());
            clock.VerifyExtension(e => e.FirstDay.Set(DayOfWeek.Saturday), Times.Once);
        }

        // The setter's setup kept the real one from running
        Assert.Equal(DayOfWeek.Monday, planner.FirstDay());
    }

    [Fact]
    public void SetupExtension_StaticClassPropertyAndVoidMethod_Apply()
    {
        var planner = new Planner(_folder);
        using var settings = new AppSettingsStaticMock();
        settings.SetupExtension(e => e.Theme.Returns("dark"));
        settings.SetupExtension(e => e.Reset());

        planner.Reset();

        Assert.Equal("dark", planner.Theme());
        settings.VerifyExtension(e => e.Reset(), Times.Once);
    }

    [Fact]
    public void SetupExtension_VoidMethodCallback_GetsTypedArguments()
    {
        var saved = new List<(string Path, string Json)>();
        using var file = new FileStaticMock();
        file.SetupExtension(e => e.WriteAllJson(Any<string>(), Any<string>()).Callback((path, json) => saved.Add((path, json))));

        new Planner(_folder).Save("a.json", "[]");

        Assert.Equal([(InFolder("a.json"), "[]")], saved);
    }

    [Fact]
    public void VerifyNoOtherCalls_OwnAndExtensionStatics_AreCoveredTogether()
    {
        using var rates = new StaticMock<ExchangeRates>();
        rates.Setup(s => s.Rate(Any<string>()).Returns(2m));
        rates.SetupExtension(e => e.Inverse(Any<string>()).Returns(0.5m));

        // Log is called too, but this mock's lambdas never name it
        new PriceService().Convert(1m, "USD");
        new Planner(_folder).Inverse("EUR");

        var exception = Assert.Throws<MockException>(rates.VerifyNoOtherCalls);
        Assert.Contains("ExchangeRates.Rate(\"USD\")", exception.Message, StringComparison.Ordinal);
        Assert.Contains("ExchangeRatesExtensions.Inverse(\"EUR\")", exception.Message, StringComparison.Ordinal);
        Assert.DoesNotContain("Log", exception.Message, StringComparison.Ordinal);

        rates.Verify(s => s.Rate("USD"), Times.Once);
        exception = Assert.Throws<MockException>(rates.VerifyNoOtherCalls);
        Assert.DoesNotContain("ExchangeRates.Rate", exception.Message, StringComparison.Ordinal);

        rates.VerifyExtension(e => e.Inverse("EUR"), Times.Once);
        rates.VerifyNoOtherCalls();
    }

    [Fact]
    public void VerifyExtension_Fails_NamesTheDeclaringClass()
    {
        var planner = new Planner(_folder);
        using var clock = new StaticMock<DateTime>();
        clock.SetupExtension(e => e.FirstDay.Set(Any<DayOfWeek>()));

        planner.ChangeFirstDay(DayOfWeek.Friday);

        var exception = Assert.Throws<MockException>(() => clock.VerifyExtension(e => e.Tomorrow, Times.Once));
        Assert.StartsWith("Expected DateTimeExtensions.Tomorrow to be called exactly once, but it was called 0 times.", exception.Message, StringComparison.Ordinal);
        Assert.Contains("DateTimeExtensions.FirstDay = Friday", exception.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void Loose_UnmatchedArguments_ReturnDefault()
    {
        using var rates = new StaticMock<ExchangeRates>();
        rates.SetupExtension(e => e.Inverse("USD").Returns(0.5m));

        Assert.Equal(0m, new Planner(_folder).Inverse("GBP"));
    }

    [Fact]
    public void Strict_UnmatchedArguments_ThrowLikeOwnStatics()
    {
        using var rates = new StaticMock<ExchangeRates>(MockBehavior.Strict);
        rates.Setup(s => s.Rate("USD").Returns(2m));
        rates.SetupExtension(e => e.Inverse("USD").Returns(0.5m));

        var own = Assert.Throws<MockException>(() => new PriceService().Convert(1m, "GBP"));
        var extension = Assert.Throws<MockException>(() => new Planner(_folder).Inverse("GBP"));

        Assert.Equal("ExchangeRates.Rate(\"GBP\") was called on a strict mock, but has no setup.", own.Message);
        Assert.Equal("ExchangeRatesExtensions.Inverse(\"GBP\") was called on a strict mock, but has no setup.", extension.Message);
    }

    [Fact]
    public void SetupExtension_SeveralMocks_LatestWithSetupAnswers()
    {
        var planner = new Planner(_folder);
        using var outer = new StaticMock<ExchangeRates>();
        outer.SetupExtension(e => e.Inverse(Any<string>()).Returns(2m));
        using var inner = new StaticMock<ExchangeRates>();
        inner.SetupExtension(e => e.Inverse("USD").Returns(3m));

        // Both record; the inner one answers USD, the outer one the rest
        Assert.Equal(3m, planner.Inverse("USD"));
        Assert.Equal(2m, planner.Inverse("EUR"));
        outer.VerifyExtension(e => e.Inverse(Any<string>()), Times.Exactly(2));
        inner.VerifyExtension(e => e.Inverse("EUR"), Times.Once);
    }

    [Fact]
    public async Task SetupExtension_Flow_FollowsTheTestButNotOtherWork()
    {
        var planner = new Planner(_folder);
        using var clock = new StaticMock<DateTime>();
        clock.SetupExtension(e => e.Tomorrow.Returns(_date));

        await Task.Yield();
        Assert.Equal(_date, await Task.Run(planner.NextRun));

        // Work that doesn't flow the test's ExecutionContext (e.g. a parallel test) runs the real code
        var outside = new TaskCompletionSource<DateTime>();
        ThreadPool.UnsafeQueueUserWorkItem(_ => outside.SetResult(planner.NextRun()), null);
        Assert.NotEqual(_date, await outside.Task.ConfigureAwait(true));
    }

    [Fact]
    public void SetupExtension_LambdaWithoutCall_ThrowsNamingSetupExtension()
    {
        using var clock = new StaticMock<DateTime>();

        var exception = Assert.Throws<MockException>(() => clock.SetupExtension(static _ => null!));

        Assert.Equal("The lambda passed to SetupExtension must make one call on the mock and return it, such as e => e.Tomorrow.Returns(tomorrow).", exception.Message);
    }
}
