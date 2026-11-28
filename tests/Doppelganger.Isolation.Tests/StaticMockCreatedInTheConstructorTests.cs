namespace Doppelganger.Isolation.Tests;

// xUnit runs the constructor in the test's async flow, so a mock created there is active in the test
public sealed class StaticMockCreatedInTheConstructorTests : IDisposable
{
    private readonly StaticMock<DateTime> _clock = new();

    public StaticMockCreatedInTheConstructorTests() => _clock.Setup(s => s.Now.Returns(LifetimeClock.FixedNow));

    [Fact]
    public void StaticMock_SynchronousTest_IsActive() => Assert.Equal(LifetimeClock.FixedNow, LifetimeClock.Stamp());

    [Fact]
    public async Task StaticMock_AsyncTest_IsActive()
    {
        await Task.Yield();
        Assert.Equal(LifetimeClock.FixedNow, LifetimeClock.Stamp());
    }

    [Fact]
    public void Setup_InTheTest_AddsToTheMock()
    {
        var later = LifetimeClock.FixedNow.AddHours(1);
        _clock.Setup(s => s.Now.Returns(later));

        Assert.Equal(later, LifetimeClock.Stamp());
    }

    public void Dispose() => _clock.Dispose();
}
