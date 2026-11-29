using System.Diagnostics.CodeAnalysis;

namespace Doppelganger.Isolation.Tests;

// AsyncLocal changes end when an async method returns, but xUnit v3 tells which test is running, so the mock stays
// active in the test that created it
public sealed class StaticMockCreatedInAnAsyncInitializeAsyncTests : IAsyncLifetime
{
    private StaticMock<DateTime>? _clock;

    [SuppressMessage("Doppelganger", "DOPPEL006:Static mock created in an async method and kept beyond it", Justification = "What this test shows")]
    public async ValueTask InitializeAsync()
    {
        await Task.Yield();
        _clock = new StaticMock<DateTime>();
        _clock.Setup(s => s.Now.Returns(LifetimeClock.FixedNow));
    }

    [Fact]
    public void StaticMock_InTheTest_IsActive() => Assert.Equal(LifetimeClock.FixedNow, LifetimeClock.Stamp());

    [Fact]
    public void Setup_InTheTest_AddsToTheMock()
    {
        _clock!.Setup(s => s.Now.Returns(LifetimeClock.FixedNow.AddDays(1)));

        Assert.Equal(LifetimeClock.FixedNow.AddDays(1), LifetimeClock.Stamp());
    }

    public ValueTask DisposeAsync()
    {
        _clock?.Dispose();
        return ValueTask.CompletedTask;
    }
}
