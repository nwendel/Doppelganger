using Doppelganger.Isolation.Target;

namespace Doppelganger.Isolation.Tests;

/// <summary>
/// Generic non-virtual members and generic statics: set up per type argument, as on any mock. Reference type
/// arguments share one compiled body, which the mock still tells apart.
/// </summary>
public class GenericMethodTests
{
    private static readonly Template _template = new("invoice");
    private static readonly CustomTemplate _custom = new("reminder");

    [Fact]
    public void Setup_NonVirtualGeneric_MatchesDerivedTypeArguments()
    {
        var store = new Mock<TemplateStore>();
        store.Setup(b => b.Save(Any<Template>()).Returns(true));

        Assert.True(store.Instance.Save(_template));
        Assert.True(new TemplatePublisher(store.Instance, new Mock<TaxTable>().Instance).Publish("reminder"));
        store.Verify(c => c.Save(Any<Template>()), Times.Exactly(2));
        store.Verify(c => c.Save(Any<CustomTemplate>()), Times.Once);
    }

    [Fact]
    public void Setup_NonVirtualGeneric_TellsSharedInstantiationsApart()
    {
        var store = new Mock<TemplateStore>();
        store.Setup(b => b.Count<Template>().Returns(1));
        store.Setup(b => b.Count<CustomTemplate>().Returns(10));
        store.Setup(b => b.Count<int>().Returns(100));
        store.Setup(b => b.Load<Template>("invoice").Returns(_template));
        store.Setup(b => b.Load<CustomTemplate>("invoice").Returns(_custom));

        Assert.Equal(11, new TemplatePublisher(store.Instance, new Mock<TaxTable>().Instance).Pending());
        Assert.Equal(100, store.Instance.Count<int>());
        Assert.Equal(0, store.Instance.Count<string>());
        Assert.Same(_template, store.Instance.Load<Template>("invoice"));
        Assert.Same(_custom, store.Instance.Load<CustomTemplate>("invoice"));
        store.Verify(c => c.Count<string>(), Times.Once);
    }

    [Fact]
    public void Strict_NonVirtualGenericWithoutSetupForTheTypeArgument_Throws()
    {
        var store = new Mock<TemplateStore>(MockBehavior.Strict);
        store.Setup(b => b.Count<Template>().Returns(1));

        Assert.Equal(1, store.Instance.Count<CustomTemplate>());
        Assert.Throws<MockException>(() => store.Instance.Count<string>());
    }

    [Fact]
    public void NonVirtualGeneric_OtherInstance_RunsTheRealCode()
    {
        var store = new Mock<TemplateStore>();
        store.Setup(b => b.Save(Any<Template>()).Returns(true));

        Assert.Throws<InvalidOperationException>(() => new TemplateStore("db").Save(_custom));
    }

    [Fact]
    public void Setup_NonVirtualGenericOut_AssignsTheValue()
    {
        var store = new Mock<TemplateStore>();
        store.Setup(b => b.TryFind("reminder", out Out(_custom)).Returns(true));
        store.Setup(b => b.TryFind("answer", out Out(42)).Returns(true));

        Assert.True(store.Instance.TryFind<CustomTemplate>("reminder", out var found));
        Assert.Same(_custom, found);
        Assert.True(store.Instance.TryFind<int>("answer", out var answer));
        Assert.Equal(42, answer);
        Assert.False(store.Instance.TryFind<int>("other", out answer));
        Assert.Equal(0, answer);
    }

    [Fact]
    public void Setup_SealedGeneric_MatchesByTypeArgument()
    {
        var taxes = new Mock<TaxTable>();
        taxes.Setup(b => b.Lookup(25).Returns(0.25m));
        taxes.Setup(b => b.Lookup("food").Returns(0.12m));

        Assert.Equal(0.25m, new TemplatePublisher(new Mock<TemplateStore>().Instance, taxes.Instance).Tax(25));
        Assert.Equal(0.12m, taxes.Instance.Lookup("food"));
        Assert.Equal(0m, taxes.Instance.Lookup(25L));
        taxes.Verify(c => c.Lookup(Any<int>()), Times.Once);
    }

    [Fact]
    public void Setup_GenericStatic_MatchesByTypeArgument()
    {
        using var rates = new StaticMock<ExchangeRates>();
        rates.Setup(s => s.Parse<decimal>(Any<string>()).Returns(1.5m));
        rates.Setup(s => s.Parse<int>(Any<string>()).ReturnsUsing(text => text.Length));
        rates.Setup(s => s.Parse<Template>("invoice").Returns(_template));

        Assert.Equal(1.5m, new TemplatePublisher(new Mock<TemplateStore>().Instance, new Mock<TaxTable>().Instance).Rate("1.5"));
        Assert.Equal(3, ExchangeRates.Parse<int>("abc"));
        Assert.Same(_template, ExchangeRates.Parse<Template>("invoice"));
        rates.Verify(s => s.Parse<decimal>("1.5"), Times.Once);
        rates.Verify(s => s.Parse<int>(Any<string>()), Times.Once);
    }

    [Fact]
    public void GenericStatic_TypeArgumentWithoutSetup_RunsItsRealCode()
    {
        using var rates = new StaticMock<ExchangeRates>();
        rates.Setup(s => s.Parse<decimal>(Any<string>()).Returns(1.5m));

        Assert.Throws<InvalidOperationException>(() => ExchangeRates.Parse<string>("1.5"));
        Assert.Throws<InvalidOperationException>(() => ExchangeRates.Parse<double>("1.5"));
    }

    [Fact]
    public void Setup_GenericStatic_MatchesDerivedTypeArguments()
    {
        using var rates = new StaticMock<ExchangeRates>();
        rates.Setup(s => s.Publish(Any<Template>()).Returns(true));

        Assert.True(new TemplatePublisher(new Mock<TemplateStore>().Instance, new Mock<TaxTable>().Instance).Announce("reminder"));
        Assert.True(ExchangeRates.Publish(_template));
        rates.Verify(s => s.Publish(Any<CustomTemplate>()), Times.Once);
        rates.Verify(s => s.Publish(Any<Template>()), Times.Exactly(2));
        rates.VerifyNoOtherCalls();
    }

    [Fact]
    public void Setup_GenericStaticOfStaticClass_MatchesByTypeArgument()
    {
        using var settings = new AppSettingsStaticMock();
        settings.Setup(s => s.Read<int>("retries").Returns(3));
        settings.Setup(s => s.Read<string>("name").Returns("Doppelganger"));

        Assert.Equal(3, new TemplatePublisher(new Mock<TemplateStore>().Instance, new Mock<TaxTable>().Instance).Retries());
        Assert.Equal("Doppelganger", AppSettings.Read<string>("name"));
        Assert.Throws<InvalidOperationException>(() => AppSettings.Read<Template>("name"));
        settings.Verify(s => s.Read<int>(Any<string>()), Times.Once);
    }

    // Only this test uses Convert, so its instantiations are compiled before the profiler rewrites it
    [Fact]
    public void Setup_GenericStaticCalledBeforeTheMock_AppliesToCompiledInstantiations()
    {
        Assert.Throws<InvalidOperationException>(() => ExchangeRates.Convert<string>(1m));
        Assert.Throws<InvalidOperationException>(() => ExchangeRates.Convert<int>(1m));

        using var rates = new StaticMock<ExchangeRates>();
        rates.Setup(s => s.Convert<string>(Any<decimal>()).Returns("one"));
        rates.Setup(s => s.Convert<int>(Any<decimal>()).Returns(1));

        Assert.Equal("one", ExchangeRates.Convert<string>(1m));
        Assert.Equal(1, ExchangeRates.Convert<int>(1m));
    }

    [Fact]
    public void GenericStatic_AfterDispose_RunsItsRealCode()
    {
        using (var rates = new StaticMock<ExchangeRates>())
        {
            rates.Setup(s => s.Parse<decimal>(Any<string>()).Returns(1.5m));
            Assert.Equal(1.5m, ExchangeRates.Parse<decimal>("1.5"));
        }

        Assert.Throws<InvalidOperationException>(() => ExchangeRates.Parse<decimal>("1.5"));
    }
}
