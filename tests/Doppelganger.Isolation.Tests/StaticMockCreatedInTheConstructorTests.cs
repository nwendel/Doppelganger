namespace Doppelganger.Isolation.Tests;

// xUnit runs the constructor in the test's async flow, so a mock created there is active in the test
public sealed class StaticMockCreatedInTheConstructorTests : IDisposable
{
    private readonly StaticMock<DateTime> _clock = new();

    public StaticMockCreatedInTheConstructorTests() => _clock.Setup(s => s.Now.Returns(LifetimeClock.FixedNow));

    [Fact]
    public void Is_active_in_a_synchronous_test() => Assert.Equal(LifetimeClock.FixedNow, LifetimeClock.Stamp());

    [Fact]
    public async Task Is_active_in_an_async_test()
    {
        await Task.Yield();
        Assert.Equal(LifetimeClock.FixedNow, LifetimeClock.Stamp());
    }

    [Fact]
    public void Can_be_set_up_further_in_the_test()
    {
        var later = LifetimeClock.FixedNow.AddHours(1);
        _clock.Setup(s => s.Now.Returns(later));

        Assert.Equal(later, LifetimeClock.Stamp());
    }

    public void Dispose() => _clock.Dispose();
}
