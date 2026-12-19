namespace Doppelganger.Isolation.Tests;

// A fixture's async flow doesn't reach the tests, but xUnit v3 tells which class or collection a fixture is created
// for, so a mock created in one is active in the tests of that class or collection
public sealed class StaticMockCreatedInAClassFixtureTests(ClockFixture fixture) : IClassFixture<ClockFixture>
{
    [Fact]
    public void StaticMock_InATestOfTheClass_IsActive() => Assert.Equal(LifetimeClock.FixedNow, LifetimeClock.Stamp());

    [Fact]
    public async Task StaticMock_InAnAsyncTestOfTheClass_IsActive()
    {
        await Task.Yield();
        Assert.Equal(LifetimeClock.FixedNow, LifetimeClock.Stamp());
        fixture.Clock.Verify(s => s.Now, t => t.AtLeast(1));
    }

    [Fact]
    public async Task StaticMock_WorkOutsideTheTest_SeesTheRealClock()
    {
        Task<DateTime> stamped;
        using (ExecutionContext.SuppressFlow())
        {
            stamped = Task.Run(LifetimeClock.Stamp, CancellationToken.None);
        }

        Assert.NotEqual(LifetimeClock.FixedNow, await stamped.ConfigureAwait(true));
    }
}
