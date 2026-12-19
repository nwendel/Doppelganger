using Doppelganger.Isolation.Target;

namespace Doppelganger.Isolation.Tests;

/// <summary>
/// ref, out and in parameters of the members only Doppelganger.Isolation can mock: non-virtual members, statics and
/// extension members. They are set up and verified as on any mock, and assigned in the code under test.
/// </summary>
public class ByReferenceTests
{
    private static readonly Invoice _invoice = new(42, 100m);

    // A folder that doesn't exist, so a file call that isn't mocked fails
    private readonly string _folder = Path.Combine(Path.GetTempPath(), "doppelganger-" + Guid.NewGuid().ToString("N"));

    [Fact]
    public void Setup_NonVirtualAndSealedOut_AssignsTheValues()
    {
        var repository = new Mock<InvoiceRepository>();
        var taxes = new Mock<TaxTable>();
        repository.Setup(b => b.TryLoad(42, out Out<Invoice?>(_invoice)).Returns(true));
        taxes.Setup(b => b.TryRate(Any<string>(), out Out(0.25m)).Returns(true));
        var service = new BillingService(repository.Instance, taxes.Instance);

        Assert.Equal(125m, service.TryBill(42));
        Assert.Null(service.TryBill(1));
        repository.Verify(c => c.TryLoad(Any<int>(), out _), t => t.Exactly(2));
        taxes.Verify(c => c.TryRate("standard", out _), t => t.Once);
    }

    [Fact]
    public void ReturnsUsing_NonVirtualOut_ComputesTheValue()
    {
        var repository = new Mock<InvoiceRepository>();
        repository.Setup(b => b.TryLoad(Any<int>(), out _).ReturnsUsing((int id, out Invoice? invoice) =>
        {
            invoice = new Invoice(id, 10m);
            return id > 0;
        }));

        Assert.True(repository.Instance.TryLoad(7, out var loaded));
        Assert.Equal(new Invoice(7, 10m), loaded);
        Assert.False(repository.Instance.TryLoad(0, out _));
    }

    [Fact]
    public void Loose_NonVirtualOutWithoutSetup_AssignsTheDefault()
    {
        var taxes = new Mock<TaxTable>();
        var rate = 5m;

        Assert.False(taxes.Instance.TryRate("food", out rate));
        Assert.Equal(0m, rate);
    }

    [Fact]
    public void Callback_NonVirtualRef_AssignsAndMatchesByValue()
    {
        var repository = new Mock<InvoiceRepository>();
        repository.Setup(b => b.Renumber(ref Ref(Any<int>(id => id < 100))).Callback((ref int id) => id += 1000));
        var service = new BillingService(repository.Instance, new Mock<TaxTable>().Instance);

        Assert.Equal(1042, service.Renumber(42));
        Assert.Equal(500, service.Renumber(500));
        repository.Verify(c => c.Renumber(ref Ref(42)), t => t.Once);
        repository.Verify(c => c.Renumber(ref Ref(Any<int>())), t => t.Exactly(2));
    }

    [Fact]
    public void Setup_NonVirtualIn_MatchesByValue()
    {
        var repository = new Mock<InvoiceRepository>();
        repository.Setup(b => b.Discount(in Ref(100m)).Returns(10m));
        var service = new BillingService(repository.Instance, new Mock<TaxTable>().Instance);

        Assert.Equal(90m, service.Discounted(100m));
        Assert.Equal(50m, service.Discounted(50m));
        repository.Verify(c => c.Discount(in Ref(Any<decimal>())), t => t.Exactly(2));
    }

    [Fact]
    public void Setup_StaticOut_AssignsTheValueUntilDisposed()
    {
        var service = new PriceService();

        using (var rates = new StaticMock<ExchangeRates>())
        {
            rates.Setup(s => s.TryRate("SEK", out Out(11m)).Returns(true));

            Assert.Equal(22m, service.TryConvert(2m, "SEK"));
            Assert.Null(service.TryConvert(2m, "NOK"));
            rates.Verify(s => s.TryRate(Any<string>(), out _), t => t.Exactly(2));
        }

        Assert.Throws<InvalidOperationException>(() => service.TryConvert(2m, "SEK"));
    }

    [Fact]
    public void ReturnsUsing_StaticOut_ComputesTheValue()
    {
        using var rates = new StaticMock<ExchangeRates>();
        rates.Setup(s => s.TryRate(Any<string>(), out _).ReturnsUsing((string currency, out decimal rate) =>
        {
            rate = currency.Length;
            return true;
        }));

        Assert.Equal(6m, new PriceService().TryConvert(2m, "SEK"));
    }

    [Fact]
    public void Callback_StaticRef_AssignsTheValue()
    {
        using var rates = new StaticMock<ExchangeRates>();
        rates.Setup(s => s.Round(ref Ref(Any<decimal>())).Callback((ref decimal amount) => amount = 1m));

        Assert.Equal(1m, new PriceService().Rounded(2.346m));
        rates.Verify(s => s.Round(ref Ref(2.346m)), t => t.Once);
    }

    [Fact]
    public void StaticMock_RefWithoutSetup_LeavesTheValue()
    {
        using var rates = new StaticMock<ExchangeRates>();
        rates.Setup(s => s.Rate("SEK").Returns(11m));

        // Round has no setup, so it doesn't assign the ref argument
        Assert.Equal(2.346m, new PriceService().Rounded(2.346m));
    }

    [Fact]
    public void Setup_StaticIn_MatchesByValue()
    {
        using var rates = new StaticMock<ExchangeRates>();
        rates.Setup(s => s.Fee(in Ref(100m)).Returns(1m));
        var service = new PriceService();

        Assert.Equal(101m, service.WithFee(100m));
        Assert.Equal(50m, service.WithFee(50m));
        rates.Verify(s => s.Fee(in Ref(Any<decimal>())), t => t.Exactly(2));
    }

    [Fact]
    public void Setup_StaticClassOut_AssignsTheValue()
    {
        using var settings = new AppSettingsStaticMock();
        settings.Setup(s => s.TryRead("theme", out Out<string?>("dark")).Returns(true));
        var service = new PriceService();

        Assert.Equal("dark", service.Setting("theme"));
        Assert.Equal("(none)", service.Setting("font"));
        settings.Verify(s => s.TryRead("theme", out _), t => t.Once);
    }

    [Fact]
    public void Setup_FrameworkStaticOut_AssignsTheValue()
    {
        var latest = new Version(9, 9);
        using var versions = new StaticMock<Version>();
        versions.Setup(s => s.TryParse("latest", out Out<Version?>(latest)).Returns(true));

        Assert.True(CodeUnderTest.TryParseVersion("latest", out var version));
        Assert.Same(latest, version);
        versions.Verify(s => s.TryParse("latest", out _), t => t.Once);
    }

    [Fact]
    public void ReturnsUsing_FrameworkStructStaticOut_ComputesTheValue()
    {
        bool parsed;
        int value;

        using (var numbers = new StaticMock<int>())
        {
            numbers.Setup(s => s.TryParse(Any<string>(), out _).ReturnsUsing((string? text, out int result) =>
            {
                result = text?.Length ?? 0;
                return true;
            }));

            parsed = CodeUnderTest.TryParse("forty-two", out value);
        }

        Assert.True(parsed);
        Assert.Equal(9, value);
        Assert.False(CodeUnderTest.TryParse("forty-two", out int _));
    }

    [Fact]
    public void SetupExtension_Out_AssignsTheValueOnTheMockOnly()
    {
        var shape = new Mock<IShape>();
        shape.SetupExtension(e => e.TryDescribe("big", out Out("a big one")).Returns(true));
        var report = new ShapeReport();

        Assert.Equal("a big one", report.TryDescribe(shape.Instance, "big"));
        Assert.Null(report.TryDescribe(shape.Instance, "small"));
        Assert.Equal("big square", report.TryDescribe(new Square(), "big"));
        shape.VerifyExtension(e => e.TryDescribe(Any<string>(), out _), t => t.Exactly(2));
    }

    [Fact]
    public void SetupExtension_ExtensionBlockRef_AssignsTheValue()
    {
        var shape = new Mock<IShape>();
        shape.SetupExtension(e => e.Grow(ref Ref(Any<double>())).Callback((ref double size) => size += 97));
        var report = new ShapeReport();

        Assert.Equal(99, report.Grow(shape.Instance, 2));
        Assert.Equal(8, report.Grow(new Square(), 2));
        shape.VerifyExtension(e => e.Grow(ref Ref(2d)), t => t.Once);
    }

    [Fact]
    public void SetupExtension_GenericExtensionMethodOut_AssignsTheValue()
    {
        var numbers = new Mock<IEnumerable<int>>();
        numbers.SetupExtension(e => e.TryGetNonEnumeratedCount(out Out(5)).Returns(true));

        Assert.True(CodeUnderTest.TryGetNonEnumeratedCount(numbers.Instance, out var count));
        Assert.Equal(5, count);
        Assert.True(CodeUnderTest.TryGetNonEnumeratedCount(new List<int> { 1 }, out count));
        Assert.Equal(1, count);
    }

    [Fact]
    public void SetupExtension_StaticOut_AssignsTheValue()
    {
        var planner = new Planner(_folder);
        using var rates = new StaticMock<ExchangeRates>();
        rates.SetupExtension(e => e.TryInverse("SEK", out Out(0.1m)).Returns(true));

        Assert.Equal(0.1m, planner.TryInverse("SEK"));
        Assert.Null(planner.TryInverse("NOK"));
        rates.VerifyExtension(e => e.TryInverse(Any<string>(), out _), t => t.Exactly(2));
    }

    [Fact]
    public void SetupExtension_StaticClassOut_ComputesTheValue()
    {
        var planner = new Planner(_folder);

        using (var file = new FileStaticMock())
        {
            file.SetupExtension(e => e.TryReadAllJson(Any<string>(), out _).ReturnsUsing((string path, out string json) =>
            {
                json = Path.GetFileName(path);
                return true;
            }));

            Assert.Equal("a.json", planner.TryLoad("a.json"));
        }

        Assert.Throws<DirectoryNotFoundException>(() => planner.TryLoad("a.json"));
    }

    private sealed class Square : IShape
    {
        public string Name => "square";

        public double Area() => 4;
    }
}
