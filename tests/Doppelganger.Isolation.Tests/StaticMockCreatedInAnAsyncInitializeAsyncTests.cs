using System.Diagnostics.CodeAnalysis;

namespace Doppelganger.Isolation.Tests;

// An async method's AsyncLocal changes end when it returns, so a mock created in an async InitializeAsync is only
// active inside it, not in the test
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
    public void Is_not_active_in_the_test() => Assert.NotEqual(LifetimeClock.FixedNow, LifetimeClock.Stamp());

    [Fact]
    public void Throws_when_set_up_in_the_test()
        => Assert.Throws<MockException>(() => _clock!.Setup(s => s.Now.Returns(LifetimeClock.FixedNow)));

    public ValueTask DisposeAsync()
    {
        _clock?.Dispose();
        return ValueTask.CompletedTask;
    }
}
