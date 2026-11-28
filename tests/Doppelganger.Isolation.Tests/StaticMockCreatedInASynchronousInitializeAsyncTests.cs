namespace Doppelganger.Isolation.Tests;

// An InitializeAsync that doesn't await runs in the test's async flow, so a mock created there is active in the test
public sealed class StaticMockCreatedInASynchronousInitializeAsyncTests : IAsyncLifetime
{
    private StaticMock<DateTime>? _clock;

    public ValueTask InitializeAsync()
    {
        _clock = new StaticMock<DateTime>();
        _clock.Setup(s => s.Now.Returns(LifetimeClock.FixedNow));
        return ValueTask.CompletedTask;
    }

    [Fact]
    public void StaticMock_InTheTest_IsActive() => Assert.Equal(LifetimeClock.FixedNow, LifetimeClock.Stamp());

    public ValueTask DisposeAsync()
    {
        _clock?.Dispose();
        return ValueTask.CompletedTask;
    }
}
