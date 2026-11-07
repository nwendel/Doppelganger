using Doppelganger.Isolation.Target;

namespace Doppelganger.Isolation.Tests;

public class StaticMockTests
{
    private static readonly DateTime _fixedNow = new(2026, 11, 7, 9, 0, 0, DateTimeKind.Local);

    [Fact]
    public void Mocks_DateTime_Now_called_from_production_code_until_disposed()
    {
        var service = new InvoiceService(new Calculator());

        using (var clock = new StaticMock<DateTime>())
        {
            clock.Setup(s => s.Now.Returns(_fixedNow));

            Assert.Equal(_fixedNow, service.Stamp());
            clock.Verify(s => s.Now, Times.Once);
        }

        Assert.NotEqual(_fixedNow, service.Stamp());
    }

    [Fact]
    public void Returns_a_value_computed_from_the_real_static()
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
    public async Task Flows_with_the_test_but_not_to_other_work()
    {
        var service = new InvoiceService(new Calculator());
        using var clock = new StaticMock<DateTime>();
        clock.Setup(s => s.Now.Returns(_fixedNow));

        await Task.Yield();
        Assert.Equal(_fixedNow, await Task.Run(service.Stamp));

        // Work that doesn't flow the test's ExecutionContext, like another test running in parallel, sees the real clock
        var outside = new TaskCompletionSource<DateTime>();
        ThreadPool.UnsafeQueueUserWorkItem(_ => outside.SetResult(service.Stamp()), null);
        Assert.NotEqual(_fixedNow, await outside.Task.ConfigureAwait(true));
    }

    [Fact]
    public void Matches_arguments_with_values_and_matchers()
    {
        var service = new PriceService();
        using var rates = new StaticMock<ExchangeRates>();
        rates.Setup(s => s.Rate("USD").Returns(2m));
        rates.Setup(s => s.Rate(Any<string>(), "EUR").Returns(3m));

        Assert.Equal(20m, service.Convert(10m, "USD"));
        Assert.Equal(30m, service.Cross(10m, "SEK", "EUR"));
        rates.Verify(s => s.Rate(Any<string>()), Times.Once);
        rates.Verify(s => s.Rate("SEK", Any<string>()), Times.Once);
    }

    [Fact]
    public void Runs_the_real_code_of_statics_without_a_setup_and_still_verifies_them()
    {
        var service = new PriceService();
        using var rates = new StaticMock<ExchangeRates>();
        rates.Setup(s => s.Rate(Any<string>()).Returns(1m));

        service.Convert(42m, "NOK");

        Assert.Contains("Converting 42 to NOK", ExchangeRates.Logged);
        rates.Verify(s => s.Log("Converting 42 to NOK"), Times.Once);
    }

    [Fact]
    public void Verifies_a_static_that_only_the_verify_names()
    {
        var service = new PriceService();
        using var rates = new StaticMock<ExchangeRates>();
        rates.Setup(s => s.Rate(Any<string>()).Returns(1m));

        service.Convert(7m, "DKK");

        // Log is named only by this Verify, after the call, and by other tests: the mock recorded it from its creation
        rates.Verify(s => s.Log(Any<string>()), Times.Once);
    }

    [Fact]
    public void Answers_unmatched_arguments_with_the_default_value_when_loose()
    {
        using var rates = new StaticMock<ExchangeRates>();
        rates.Setup(s => s.Rate("USD").Returns(2m));

        Assert.Equal(0m, new PriceService().Convert(5m, "GBP"));

        // An overload is a member of its own, which runs its real code without a setup
        Assert.Throws<InvalidOperationException>(() => new PriceService().Cross(1m, "USD", "SEK"));
    }

    [Fact]
    public void Throws_for_unmatched_arguments_when_strict()
    {
        using var rates = new StaticMock<ExchangeRates>(MockBehavior.Strict);
        rates.Setup(s => s.Rate("USD").Returns(2m));

        var exception = Assert.Throws<MockException>(() => new PriceService().Convert(5m, "GBP"));
        Assert.Contains("Rate", exception.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void Sets_up_and_verifies_static_properties()
    {
        var service = new PriceService();
        using (var rates = new StaticMock<ExchangeRates>())
        {
            rates.Setup(s => s.BaseCurrency.Returns("CHF"));
            rates.Setup(s => s.BaseCurrency.Set(Any<string>()));

            service.Rebase("JPY");

            Assert.Equal("5 CHF", service.Describe(5m));
            rates.Verify(s => s.BaseCurrency.Set("JPY"), Times.Once);
        }

        // The setter's setup kept the real one from running
        Assert.Equal("5 EUR", service.Describe(5m));
    }

    [Fact]
    public void Sets_up_internal_statics()
    {
        using var rates = new StaticMock<ExchangeRates>();
        rates.Setup(s => s.Version.Returns(7));

        Assert.Equal(7, new PriceService().Version());
    }

    [Fact]
    public async Task Returns_the_result_of_async_statics()
    {
        using var rates = new StaticMock<ExchangeRates>();
        rates.Setup(s => s.RateAsync("USD").Returns(4m));

        Assert.Equal(8m, await new PriceService().ConvertAsync(2m, "USD"));
    }

    [Fact]
    public void Throws_and_computes_responses()
    {
        using var rates = new StaticMock<ExchangeRates>();
        rates.Setup(s => s.Rate("XXX").Throws<ArgumentException>());
        rates.Setup(s => s.Rate(Any<string>(), Any<string>()).ReturnsUsing((from, to) => from.Length + to.Length));

        Assert.Throws<ArgumentException>(() => new PriceService().Convert(1m, "XXX"));
        Assert.Equal(7m, new PriceService().Cross(1m, "ABC", "DEFG"));
    }

    [Fact]
    public void The_latest_mock_with_a_setup_answers()
    {
        var service = new PriceService();
        using var outer = new StaticMock<ExchangeRates>();
        outer.Setup(s => s.Rate(Any<string>()).Returns(2m));
        using var inner = new StaticMock<ExchangeRates>();
        inner.Setup(s => s.Rate("USD").Returns(3m));

        // Both record the calls; the inner one answers USD, and the outer one what the inner one has no matching setup for
        Assert.Equal(3m, service.Convert(1m, "USD"));
        Assert.Equal(2m, service.Convert(1m, "EUR"));
        outer.Verify(s => s.Rate(Any<string>()), Times.Exactly(2));
        inner.Verify(s => s.Rate("EUR"), Times.Once);
    }

    [Fact]
    public void Verify_no_other_calls_covers_the_statics_the_mock_named()
    {
        var service = new PriceService();
        using var rates = new StaticMock<ExchangeRates>();
        rates.Setup(s => s.Rate(Any<string>()).Returns(1m));

        // Log is called too, but this mock's lambdas never name it
        service.Convert(1m, "USD");

        rates.Verify(s => s.Rate("USD"), Times.Once);
        rates.VerifyNoOtherCalls();
    }

    [Fact]
    public async Task Setup_from_a_flow_where_the_mock_is_not_active_throws()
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
