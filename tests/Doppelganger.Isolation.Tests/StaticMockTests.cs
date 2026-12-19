using Doppelganger.Isolation.Target;

namespace Doppelganger.Isolation.Tests;

public class StaticMockTests
{
    private static readonly DateTime _fixedNow = new(2026, 11, 7, 9, 0, 0, DateTimeKind.Local);

    [Fact]
    public void Setup_DateTimeNow_AppliesToProductionCodeUntilDisposed()
    {
        var service = new InvoiceService(new Calculator());

        using (var clock = new StaticMock<DateTime>())
        {
            clock.Setup(s => s.Now.Returns(_fixedNow));

            Assert.Equal(_fixedNow, service.Stamp());
            clock.Verify(s => s.Now, t => t.Once);
        }

        Assert.NotEqual(_fixedNow, service.Stamp());
    }

    [Fact]
    public void ReturnsUsing_RealStatic_ComputesTheValue()
    {
        var service = new InvoiceService(new Calculator());
        var before = DateTime.Now;
        using var mock = new StaticMock<DateTime>();
        mock.Setup(x => x.Now.Returns(DateTime.Now.AddHours(1)));

        var stamped = service.Stamp();

        Assert.InRange(stamped, before.AddHours(1), DateTime.Now.AddHours(2));
        Assert.Equal(stamped, service.Stamp());
    }

    [Fact]
    public async Task StaticMock_Flow_FollowsTheTestButNotOtherWork()
    {
        var service = new InvoiceService(new Calculator());
        using var clock = new StaticMock<DateTime>();
        clock.Setup(s => s.Now.Returns(_fixedNow));

        await Task.Yield();
        Assert.Equal(_fixedNow, await Task.Run(service.Stamp));

        // Work that doesn't flow the test's ExecutionContext (e.g. a parallel test) sees the real clock
        var outside = new TaskCompletionSource<DateTime>();
        ThreadPool.UnsafeQueueUserWorkItem(_ => outside.SetResult(service.Stamp()), null);
        Assert.NotEqual(_fixedNow, await outside.Task.ConfigureAwait(true));
    }

    [Fact]
    public void Setup_ValuesAndMatchers_MatchArguments()
    {
        var service = new PriceService();
        using var rates = new StaticMock<ExchangeRates>();
        rates.Setup(s => s.Rate("USD").Returns(2m));
        rates.Setup(s => s.Rate(Any<string>(), "EUR").Returns(3m));

        Assert.Equal(20m, service.Convert(10m, "USD"));
        Assert.Equal(30m, service.Cross(10m, "SEK", "EUR"));
        rates.Verify(s => s.Rate(Any<string>()), t => t.Once);
        rates.Verify(s => s.Rate("SEK", Any<string>()), t => t.Once);
    }

    [Fact]
    public void Returns_Counted_ThenReturnsAnswersTheRest()
    {
        var service = new PriceService();
        using var rates = new StaticMock<ExchangeRates>();
        rates.Setup(s => s
            .Rate("USD")
            .Returns(2m, t => t.Once)
            .ThenReturns(3m));

        Assert.Equal(20m, service.Convert(10m, "USD"));
        Assert.Equal(30m, service.Convert(10m, "USD"));
        Assert.Equal(30m, service.Convert(10m, "USD"));
    }

    [Fact]
    public void Returns_UsedUp_FallsThroughToEarlierMock()
    {
        var service = new PriceService();
        using var outer = new StaticMock<ExchangeRates>();
        outer.Setup(s => s
            .Rate("USD")
            .Returns(1m));
        using var inner = new StaticMock<ExchangeRates>();
        inner.Setup(s => s
            .Rate("USD")
            .Returns(2m, t => t.Once));

        Assert.Equal(20m, service.Convert(10m, "USD"));
        Assert.Equal(10m, service.Convert(10m, "USD"));
        inner.Verify(s => s.Rate("USD"), t => t.Exactly(2));
    }

    [Fact]
    public void Static_WithoutSetup_DoesNothingAndIsRecorded()
    {
        var service = new PriceService();
        using var rates = new StaticMock<ExchangeRates>();
        rates.Setup(s => s.Rate(Any<string>()).Returns(1m));

        service.Convert(42m, "NOK");

        rates.Verify(s => s.Log("Converting 42 to NOK"), t => t.Once);
    }

    [Fact]
    public void Strict_StaticWithoutSetup_Throws()
    {
        using var rates = new StaticMock<ExchangeRates>(MockBehavior.Strict);
        rates.Setup(s => s.Rate(Any<string>()).Returns(1m));

        var exception = Assert.Throws<MockException>(() => new PriceService().Convert(7m, "DKK"));
        Assert.Equal("ExchangeRates.Log(\"Converting 7 to DKK\") was called on a strict mock, but has no setup.", exception.Message);
    }

    [Fact]
    public void Loose_UnmatchedArguments_ReturnDefault()
    {
        using var rates = new StaticMock<ExchangeRates>();
        rates.Setup(s => s.Rate("USD").Returns(2m));

        Assert.Equal(0m, new PriceService().Convert(5m, "GBP"));

        // An overload is a member of its own, which has no setup either
        Assert.Equal(0m, new PriceService().Cross(1m, "USD", "SEK"));
    }

    [Fact]
    public void Strict_UnmatchedArguments_Throws()
    {
        using var rates = new StaticMock<ExchangeRates>(MockBehavior.Strict);
        rates.Setup(s => s.Rate("USD").Returns(2m));

        var exception = Assert.Throws<MockException>(() => new PriceService().Convert(5m, "GBP"));
        Assert.Contains("Rate", exception.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void SetupAndVerify_StaticProperties_Work()
    {
        var service = new PriceService();
        using (var rates = new StaticMock<ExchangeRates>())
        {
            rates.Setup(s => s.BaseCurrency.Returns("CHF"));
            rates.Setup(s => s.BaseCurrency.Set(Any<string>()));

            service.Rebase("JPY");

            Assert.Equal("5 CHF", service.Describe(5m));
            rates.Verify(s => s.BaseCurrency.Set("JPY"), t => t.Once);
        }

        // The setter's setup kept the real one from running
        Assert.Equal("5 EUR", service.Describe(5m));
    }

    [Fact]
    public void Setup_InternalStatics_Apply()
    {
        using var rates = new StaticMock<ExchangeRates>();
        rates.Setup(s => s.Version.Returns(7));

        Assert.Equal(7, new PriceService().Version());
    }

    [Fact]
    public async Task Returns_AsyncStatic_ReturnsTheResult()
    {
        using var rates = new StaticMock<ExchangeRates>();
        rates.Setup(s => s.RateAsync("USD").Returns(4m));

        Assert.Equal(8m, await new PriceService().ConvertAsync(2m, "USD"));
    }

    [Fact]
    public void ThrowsAndReturnsUsing_Static_Apply()
    {
        using var rates = new StaticMock<ExchangeRates>();
        rates.Setup(s => s.Rate("XXX").Throws<ArgumentException>());
        rates.Setup(s => s.Rate(Any<string>(), Any<string>()).ReturnsUsing((from, to) => from.Length + to.Length));

        Assert.Throws<ArgumentException>(() => new PriceService().Convert(1m, "XXX"));
        Assert.Equal(7m, new PriceService().Cross(1m, "ABC", "DEFG"));
    }

    [Fact]
    public void Setup_SeveralMocks_LatestWithSetupAnswers()
    {
        var service = new PriceService();
        using var outer = new StaticMock<ExchangeRates>();
        outer.Setup(s => s.Rate(Any<string>()).Returns(2m));
        using var inner = new StaticMock<ExchangeRates>();
        inner.Setup(s => s.Rate("USD").Returns(3m));

        // Both record; the inner one answers USD, the outer one the rest
        Assert.Equal(3m, service.Convert(1m, "USD"));
        Assert.Equal(2m, service.Convert(1m, "EUR"));
        outer.Verify(s => s.Rate(Any<string>()), t => t.Exactly(2));
        inner.Verify(s => s.Rate("EUR"), t => t.Once);
    }

    [Fact]
    public void VerifyNoOtherCalls_StaticWithoutSetup_IsCovered()
    {
        var service = new PriceService();
        using var rates = new StaticMock<ExchangeRates>();
        rates.Setup(s => s.Rate(Any<string>()).Returns(1m));

        service.Convert(1m, "USD");
        rates.Verify(s => s.Rate("USD"), t => t.Once);

        var exception = Assert.Throws<MockException>(rates.VerifyNoOtherCalls);
        Assert.Contains("ExchangeRates.Log(\"Converting 1 to USD\")", exception.Message, StringComparison.Ordinal);

        rates.Verify(s => s.Log(Any<string>()), t => t.Once);
        rates.VerifyNoOtherCalls();
    }

    [Fact]
    public async Task Setup_FlowWhereMockIsNotActive_Throws()
    {
        using var clock = new StaticMock<DateTime>();
        var outside = new TaskCompletionSource<Exception?>();
        ThreadPool.UnsafeQueueUserWorkItem(
            _ =>
            {
                try
                {
                    clock.Setup(s => s.Now.Returns(_fixedNow));
                    outside.SetResult(null);
                }
                catch (MockException exception)
                {
                    outside.SetResult(exception);
                }
            },
            null);

        Assert.IsType<MockException>(await outside.Task.ConfigureAwait(true));
    }
}
