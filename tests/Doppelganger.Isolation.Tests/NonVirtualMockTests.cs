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
    public void Non_virtual_methods_are_set_up_and_called_from_production_code()
    {
        var repository = new Mock<InvoiceRepository>(x => x.New("Server=."));
        var taxes = new Mock<TaxTable>(x => x.New("SE"));
        repository.Setup(b => b.Load(42).Returns(_invoice));
        taxes.Setup(b => b.Rate("standard").Returns(0.25m));

        var total = new BillingService(repository.Instance, taxes.Instance).Bill(42);

        Assert.Equal(125m, total);
        repository.Verify(c => c.Load(42), Times.Once);
        repository.Verify(c => c.MarkSent(42), Times.Once);
        taxes.Verify(c => c.Rate(Any<string>()), Times.Once);
        repository.VerifyNoOtherCalls();
    }

    [Fact]
    public void Loose_non_virtual_members_without_setup_return_defaults()
    {
        var repository = new Mock<InvoiceRepository>(x => x.New("Server=."));

        Assert.Null(repository.Instance.Load(1));
        Assert.Null(repository.Instance.Name);

        // The constructor ran and set it, but its getter is mocked like every other member
        Assert.Null(repository.Instance.ConnectionString);
    }

    [Fact]
    public void Strict_non_virtual_members_without_setup_throw()
    {
        var taxes = new Mock<TaxTable>(x => x.New("SE"), MockBehavior.Strict);

        var exception = Assert.Throws<MockException>(() => taxes.Instance.Rate("food"));
        Assert.Equal("TaxTable.Rate(\"food\") was called on a strict mock, but has no setup.", exception.Message);
    }

    [Fact]
    public void Non_virtual_properties_and_internal_members()
    {
        var repository = new Mock<InvoiceRepository>(x => x.New("Server=."));
        repository.Setup(b => b.Pending().Returns(3));

        repository.Instance.Name = "invoices";
        Assert.Equal("invoices", repository.Instance.Name);
        repository.Verify(c => c.Name.Set("invoices"), Times.Once);

        repository.Setup(b => b.Name.Returns("set up"));
        Assert.Equal("set up: 3 pending", new BillingService(repository.Instance, new Mock<TaxTable>(x => x.New("SE")).Instance).Describe());
    }

    [Fact]
    public void Real_instances_keep_running_the_real_code()
    {
        var repository = new Mock<InvoiceRepository>(x => x.New("Server=."));
        repository.Setup(b => b.Load(42).Returns(_invoice));

        var real = new InvoiceRepository("Server=real");
        Assert.Throws<InvalidOperationException>(() => real.Load(42));
        Assert.Throws<InvalidOperationException>(() => new TaxTable("SE").Rate("standard"));
    }

    [Fact]
    public void Sealed_class_mock_is_a_real_instance_created_with_its_constructor()
    {
        var taxes = new Mock<TaxTable>(x => x.New("SE"));

        Assert.IsType<TaxTable>(taxes.Instance);
        Assert.Equal(new TaxTable("SE"), taxes.Instance);
        Assert.Equal("TaxTable(SE)", taxes.Instance.ToString());
    }

    [Fact]
    public void Equals_GetHashCode_and_ToString_keep_the_real_implementation()
    {
        var repository = new Mock<InvoiceRepository>(x => x.New("Server=."));
        var taxes = new Mock<TaxTable>(x => x.New("SE"));

        Assert.Equal("InvoiceRepository(Server=.)", repository.Instance.ToString());
        Assert.Equal(new TaxTable("SE").GetHashCode(), taxes.Instance.GetHashCode());
        Assert.Contains(taxes.Instance, new HashSet<TaxTable> { taxes.Instance });
        repository.VerifyNoOtherCalls();
        taxes.VerifyNoOtherCalls();
    }

    [Fact]
    public void Non_virtual_events_are_raised_through_the_mock()
    {
        var taxes = new Mock<TaxTable>(x => x.New("SE"));
        decimal? changed = null;
        taxes.Instance.RateChanged += (_, rate) => changed = rate;

        taxes.Raise(x => x.RateChanged += null, 0.12m);

        Assert.Equal(0.12m, changed);
    }

    [Fact]
    public void Throws_and_callbacks_work_on_non_virtual_members()
    {
        var repository = new Mock<InvoiceRepository>(x => x.New("Server=."));
        int? loaded = null;
        repository.Setup(b => b.Load(Any<int>()).Callback(id => loaded = id).Returns(_invoice));
        repository.Setup(b => b.Load(0).Throws<ArgumentOutOfRangeException>());

        Assert.Same(_invoice, repository.Instance.Load(7));
        Assert.Equal(7, loaded);
        Assert.Throws<ArgumentOutOfRangeException>(() => repository.Instance.Load(0));
    }

    [Fact]
    public async Task Setups_hold_across_await_and_threads()
    {
        var repository = new Mock<InvoiceRepository>(x => x.New("Server=."));
        repository.Setup(b => b.Load(42).Returns(_invoice));

        await Task.Yield();
        var invoice = await Task.Run(() => repository.Instance.Load(42));

        Assert.Same(_invoice, invoice);
    }

    [Fact]
    public void CallOriginal_runs_the_real_non_virtual_member()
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
