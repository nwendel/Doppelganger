namespace Doppelganger.Isolation.Tests;

public sealed class ClockFixture : IDisposable
{
    public ClockFixture() => Clock.Setup(s => s.Now.Returns(LifetimeClock.FixedNow));

    public StaticMock<DateTime> Clock { get; } = new();

    public void Dispose() => Clock.Dispose();
}
