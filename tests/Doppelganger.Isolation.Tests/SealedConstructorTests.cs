using Doppelganger.Isolation.Target;

namespace Doppelganger.Isolation.Tests;

/// <summary>
/// A sealed class's mock is registered before its constructor runs, so the calls the constructor makes on its own
/// members go through the mock, as they do for a class mock that derives from the class.
/// </summary>
public class SealedConstructorTests
{
    [Fact]
    public void Loose_mock_returns_defaults_for_members_its_constructor_calls()
    {
        var thermostat = new Mock<Thermostat>(x => x.New("hall"));

        // The real Read throws: the constructor got the mock's default instead
        Assert.Equal(0m, thermostat.Instance.InitialReading);
    }

    [Fact]
    public void Strict_mock_throws_from_its_constructor()
    {
        var exception = Assert.Throws<MockException>(() => new Mock<Thermostat>(x => x.New("hall"), MockBehavior.Strict));

        Assert.Equal("Thermostat.Read() was called on a strict mock, but has no setup.", exception.Message);
    }

    [Fact]
    public void Constructor_exceptions_are_thrown_unwrapped()
    {
        var exception = Assert.Throws<ArgumentException>(() => new Mock<Thermostat>(x => x.New(string.Empty)));

        Assert.Equal("room", exception.ParamName);
    }

    [Fact]
    public void Setups_and_verification_work_after_construction()
    {
        var thermostat = new Mock<Thermostat>(x => x.New("hall"));
        thermostat.Setup(b => b.Read().Returns(21.5m));

        Assert.Equal(21.5m, thermostat.Instance.Read());

        // The constructor's call is recorded too
        thermostat.Verify(c => c.Read(), Times.Exactly(2));
    }
}
