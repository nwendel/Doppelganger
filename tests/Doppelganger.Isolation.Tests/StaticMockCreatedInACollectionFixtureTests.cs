namespace Doppelganger.Isolation.Tests;

[Collection(ClockCollection.Name)]
public sealed class StaticMockCreatedInACollectionFixtureTests
{
    [Fact]
    public void StaticMock_InATestOfTheCollection_IsActive() => Assert.Equal(LifetimeClock.FixedNow, LifetimeClock.Stamp());
}
