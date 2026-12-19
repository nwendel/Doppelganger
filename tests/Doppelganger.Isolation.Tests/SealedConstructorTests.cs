using Doppelganger.Isolation.Target;

namespace Doppelganger.Isolation.Tests;

/// <summary>
/// With Doppelganger.Isolation, a class mock is created with <c>new Mock&lt;T&gt;()</c> and none of the class's
/// constructors runs: its validation, the calls it makes on the class's own members and its field initializers are
/// all skipped, as every member a caller can reach goes to the mock.
/// </summary>
public class SealedConstructorTests
{
    [Fact]
    public void New_SealedClass_DoesNotRunTheConstructor()
    {
        // The real constructor throws for a missing room, and reads the sensor, whose real Read throws
        var thermostat = new Mock<Thermostat>(MockBehavior.Strict);

        Assert.Equal(0m, thermostat.Instance.InitialReading);
        thermostat.VerifyNoOtherCalls();
    }

    [Fact]
    public void SetupAndVerify_SealedClass_Work()
    {
        var thermostat = new Mock<Thermostat>();
        thermostat.Setup(b => b.Read().Returns(21.5m));

        Assert.Equal(21.5m, thermostat.Instance.Read());

        // Only the test's own call is recorded: no constructor called Read
        thermostat.Verify(c => c.Read(), t => t.Once);
    }

    [Fact]
    public void New_DerivedClass_SkipsTheConstructorToo()
    {
        var repository = new Mock<InvoiceRepository>();

        // ToString keeps the real implementation, which reads the field the constructor would have set
        Assert.Equal("InvoiceRepository()", repository.Instance.ToString());
        Assert.IsAssignableFrom<InvoiceRepository>(repository.Instance);
        Assert.IsNotType<InvoiceRepository>(repository.Instance);
    }
}
