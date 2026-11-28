using System.Diagnostics.CodeAnalysis;

namespace Doppelganger.Isolation.Tests;

// AsyncLocal changes end when an async method returns, so the mock is only active inside InitializeAsync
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
    public void StaticMock_InTheTest_IsNotActive() => Assert.NotEqual(LifetimeClock.FixedNow, LifetimeClock.Stamp());

    [Fact]
    public void Setup_InTheTest_Throws()
        => Assert.Throws<MockException>(() => _clock!.Setup(s => s.Now.Returns(LifetimeClock.FixedNow)));

    public ValueTask DisposeAsync()
    {
        _clock?.Dispose();
        return ValueTask.CompletedTask;
    }
}
