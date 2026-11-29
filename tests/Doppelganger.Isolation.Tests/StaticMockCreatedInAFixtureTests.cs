using System.Diagnostics.CodeAnalysis;

namespace Doppelganger.Isolation.Tests;

// A fixture's async flow doesn't reach the tests, but xUnit v3 tells which class or collection a fixture is created
// for, so a mock created in one is active in the tests of that class or collection
[SuppressMessage("StyleCop.CSharp.MaintainabilityRules", "SA1402:FileMayOnlyContainASingleType", Justification = "The fixtures belong to their tests")]
public sealed class StaticMockCreatedInAClassFixtureTests(ClockFixture fixture) : IClassFixture<ClockFixture>
{
    [Fact]
    public void StaticMock_InATestOfTheClass_IsActive() => Assert.Equal(LifetimeClock.FixedNow, LifetimeClock.Stamp());

    [Fact]
    public async Task StaticMock_InAnAsyncTestOfTheClass_IsActive()
    {
        await Task.Yield();
        Assert.Equal(LifetimeClock.FixedNow, LifetimeClock.Stamp());
        fixture.Clock.Verify(s => s.Now, Times.AtLeast(1));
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

[Collection(ClockCollection.Name)]
[SuppressMessage("StyleCop.CSharp.MaintainabilityRules", "SA1402:FileMayOnlyContainASingleType", Justification = "The fixtures belong to their tests")]
public sealed class StaticMockCreatedInACollectionFixtureTests
{
    [Fact]
    public void StaticMock_InATestOfTheCollection_IsActive() => Assert.Equal(LifetimeClock.FixedNow, LifetimeClock.Stamp());
}

[SuppressMessage("StyleCop.CSharp.MaintainabilityRules", "SA1402:FileMayOnlyContainASingleType", Justification = "The fixtures belong to their tests")]
public sealed class ClockFixture : IDisposable
{
    public ClockFixture() => Clock.Setup(s => s.Now.Returns(LifetimeClock.FixedNow));

    public StaticMock<DateTime> Clock { get; } = new();

    public void Dispose() => Clock.Dispose();
}

[CollectionDefinition(Name)]
[SuppressMessage("StyleCop.CSharp.MaintainabilityRules", "SA1402:FileMayOnlyContainASingleType", Justification = "The fixtures belong to their tests")]
[SuppressMessage("Naming", "CA1711:Identifiers should not have incorrect suffix", Justification = "An xUnit collection definition")]
public sealed class ClockCollection : ICollectionFixture<ClockFixture>
{
    public const string Name = "Clock";
}
