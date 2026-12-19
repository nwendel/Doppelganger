using Doppelganger.Isolation.Target;
using Simulacra;

namespace Doppelganger.Isolation.Tests;

/// <summary>
/// Mock&lt;T&gt; with Doppelganger.Isolation referenced: non-virtual members and sealed classes are set up and verified like
/// virtual ones, and the code under test calls them from its own assembly.
/// </summary>
public class NonVirtualMockTests
{
    private static readonly Invoice _invoice = new(42, 100m);

    [Fact]
    public void Setup_NonVirtualMethod_AppliesToCallsFromProductionCode()
    {
        var repository = new Mock<InvoiceRepository>();
        var taxes = new Mock<TaxTable>();
        repository.Setup(b => b.Load(42).Returns(_invoice));
        taxes.Setup(b => b.Rate("standard").Returns(0.25m));

        var total = new BillingService(repository.Instance, taxes.Instance).Bill(42);

        Assert.Equal(125m, total);
        repository.Verify(c => c.Load(42), t => t.Once);
        repository.Verify(c => c.MarkSent(42), t => t.Once);
        taxes.Verify(c => c.Rate(Any<string>()), t => t.Once);
        repository.VerifyNoOtherCalls();
    }

    [Fact]
    public void Loose_NonVirtualMemberWithoutSetup_ReturnsDefault()
    {
        var repository = new Mock<InvoiceRepository>();

        Assert.Null(repository.Instance.Load(1));
        Assert.Null(repository.Instance.Name);

        // No constructor ran, and its getter is mocked like every other member
        Assert.Null(repository.Instance.ConnectionString);
    }

    [Fact]
    public void Strict_NonVirtualMemberWithoutSetup_Throws()
    {
        var taxes = new Mock<TaxTable>(MockBehavior.Strict);

        var exception = Assert.Throws<MockException>(() => taxes.Instance.Rate("food"));
        Assert.Equal("TaxTable.Rate(\"food\") was called on a strict mock, but has no setup.", exception.Message);
    }

    [Fact]
    public void Setup_NonVirtualPropertiesAndInternalMembers_Apply()
    {
        var repository = new Mock<InvoiceRepository>();
        repository.Setup(b => b.Pending().Returns(3));

        repository.Instance.Name = "invoices";
        Assert.Equal("invoices", repository.Instance.Name);
        repository.Verify(c => c.Name.Set("invoices"), t => t.Once);

        repository.Setup(b => b.Name.Returns("set up"));
        Assert.Equal("set up: 3 pending", new BillingService(repository.Instance, new Mock<TaxTable>().Instance).Describe());
    }

    [Fact]
    public void Instance_RealInstances_RunTheRealCode()
    {
        var repository = new Mock<InvoiceRepository>();
        repository.Setup(b => b.Load(42).Returns(_invoice));

        var real = new InvoiceRepository("Server=real");
        Assert.Throws<InvalidOperationException>(() => real.Load(42));
        Assert.Throws<InvalidOperationException>(() => new TaxTable("SE").Rate("standard"));
    }

    [Fact]
    public void New_SealedClass_IsCreatedWithoutAConstructor()
    {
        var taxes = new Mock<TaxTable>();

        Assert.IsType<TaxTable>(taxes.Instance);
        Assert.NotEqual(new TaxTable("SE"), taxes.Instance);
        Assert.Equal("TaxTable()", taxes.Instance.ToString());
    }

    [Fact]
    public void Instance_EqualsGetHashCodeAndToString_KeepRealImplementation()
    {
        var repository = new Mock<InvoiceRepository>();
        var taxes = new Mock<TaxTable>();

        // The real implementations run on fields no constructor set: TaxTable's GetHashCode reads a null country
        Assert.Equal("InvoiceRepository()", repository.Instance.ToString());
        Assert.True(taxes.Instance.Equals(taxes.Instance));
        Assert.Throws<NullReferenceException>(() => taxes.Instance.GetHashCode());
        repository.VerifyNoOtherCalls();
        taxes.VerifyNoOtherCalls();
    }

    [Fact]
    public void Event_NonVirtual_IsRaisedThroughTheMock()
    {
        var taxes = new Mock<TaxTable>();
        decimal? changed = null;
        taxes.Instance.RateChanged += (_, rate) => changed = rate;

        taxes.Raise(x => x.RateChanged += null, 0.12m);

        Assert.Equal(0.12m, changed);
    }

    [Fact]
    public void Setup_ThrowsAndCallbacksOnNonVirtualMembers_Apply()
    {
        var repository = new Mock<InvoiceRepository>();
        int? loaded = null;
        repository.Setup(b => b.Load(Any<int>()).Callback(id => loaded = id).Returns(_invoice));
        repository.Setup(b => b.Load(0).Throws<ArgumentOutOfRangeException>());

        Assert.Same(_invoice, repository.Instance.Load(7));
        Assert.Equal(7, loaded);
        Assert.Throws<ArgumentOutOfRangeException>(() => repository.Instance.Load(0));
    }

    [Fact]
    public async Task Setup_AcrossAwaitAndThreads_Holds()
    {
        var repository = new Mock<InvoiceRepository>();
        repository.Setup(b => b.Load(42).Returns(_invoice));

        await Task.Yield();
        var invoice = await Task.Run(() => repository.Instance.Load(42));

        Assert.Same(_invoice, invoice);
    }

    [Fact]
    public void CallOriginal_NonVirtualMember_RunsTheRealMember()
    {
        var calls = new List<string>();
        var original = new OriginalBehavior(calls);
        var taxes = Simulacrum.Create<TaxTable>(new SimulacrumConstructor("M:Doppelganger.Isolation.Target.TaxTable.#ctor(System.String)", ["SE"]), original);
        var raised = 0m;
        taxes.RateChanged += (_, rate) => raised = rate;

        taxes.Change(0.06m);

        Assert.Equal(0.06m, raised);
        Assert.Equal(["add_RateChanged", "Change"], calls);
        var exception = Assert.Throws<InvalidOperationException>(() => taxes.Rate("standard"));
        Assert.Equal("No tax rates for standard in SE", exception.Message);
    }

    // Runs every member's own implementation, recording which were called
    private sealed class OriginalBehavior(List<string> calls) : ISimulacrumBehavior
    {
        public bool AppliesTo(IMethodInvocation invocation) => true;

        public IMethodReturn Execute(IMethodInvocation invocation, ExecuteNext next)
        {
            calls.Add(invocation.Method.Name);
            return invocation.CallOriginal();
        }
    }
}
