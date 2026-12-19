using Doppelganger.Isolation.Target;

namespace Doppelganger.Isolation.Tests;

// xUnit reads DateTime.UtcNow while it runs these tests. Only the user's own reads get the mock's default, so the tests
// still run and report.
public sealed class StaticMockWithoutSetupsInAClassFixtureTests(DefaultClockFixture fixture) : IClassFixture<DefaultClockFixture>
{
    [Fact]
    public void Static_ReadByOwnCode_ReturnsTheDefault()
    {
        Assert.Equal(default, new Timekeeper().Stamp());
        Assert.Equal(default, CodeUnderTest.UtcNow());

        // The fixture's mock is shared by the class's tests, so it also counts their calls
        fixture.Clock.Verify(s => s.UtcNow, t => t.AtLeast(2));
    }

    [Fact]
    public void Static_ReadByDotNet_IsReal()
        => Assert.True(new Timekeeper().Offset() > new DateTimeOffset(2026, 1, 1, 0, 0, 0, TimeSpan.Zero));

    [Fact]
    public async Task Static_InAnAsyncTest_ReturnsTheDefault()
    {
        await Task.Delay(10, TestContext.Current.CancellationToken);

        Assert.Equal(default, new Timekeeper().Stamp());
    }
}
