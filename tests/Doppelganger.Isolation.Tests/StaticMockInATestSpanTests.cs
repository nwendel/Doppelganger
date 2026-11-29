using System.Diagnostics;
using System.Diagnostics.CodeAnalysis;

namespace Doppelganger.Isolation.Tests;

// MTP runs each MSTest test in its own activity when diagnostics are on. xUnit doesn't, so these tests start the
// activities themselves, like TestExecution.Run does.
public sealed class StaticMockInATestSpanTests
{
    private static readonly ActivitySource _platform = new("Microsoft.Testing.Platform");

    [Fact]
    public Task StaticMock_AfterCreatingAsyncMethodReturns_IsActiveInTheTest()
        => InTest("Test A", async () =>
        {
            using var clock = await CreateClockAsync().ConfigureAwait(true);

            Assert.Equal(LifetimeClock.FixedNow, LifetimeClock.Stamp());
            await Task.Run(() => Assert.Equal(LifetimeClock.FixedNow, LifetimeClock.Stamp()), TestContext.Current.CancellationToken).ConfigureAwait(true);

            // Set up further and verified in the test, outside the flow that created it
            clock.Setup(s => s.Now.Returns(LifetimeClock.FixedNow.AddHours(1)));
            Assert.Equal(LifetimeClock.FixedNow.AddHours(1), LifetimeClock.Stamp());
        });

    [Fact]
    public async Task StaticMock_AnotherTest_IsNotActive()
    {
        StaticMock<DateTime>? clock = null;
        await InTest("Test A", async () => clock = await CreateClockAsync().ConfigureAwait(true)).ConfigureAwait(true);
        try
        {
            await InTest("Test B", () =>
            {
                Assert.NotEqual(LifetimeClock.FixedNow, LifetimeClock.Stamp());
                var exception = Assert.Throws<MockException>(() => clock!.Setup(s => s.Now.Returns(LifetimeClock.FixedNow)));
                Assert.Contains("outside the test that created the mock (Test A)", exception.Message, StringComparison.Ordinal);
                return Task.CompletedTask;
            }).ConfigureAwait(true);
        }
        finally
        {
            clock?.Dispose();
        }
    }

    [Fact]
    public Task StaticMock_OutsideAnyTest_IsActiveOnlyInItsAsyncFlow()
    {
        // Without the test's ExecutionContext, neither a span nor xUnit tells which test is running
        using (ExecutionContext.SuppressFlow())
        {
            return Task.Run(CreateAndCheckAsync, CancellationToken.None);
        }

        static async Task CreateAndCheckAsync()
        {
            using var clock = await CreateClockAsync().ConfigureAwait(true);

            Assert.NotEqual(LifetimeClock.FixedNow, LifetimeClock.Stamp());
        }
    }

    // AsyncLocal changes end when the async method returns; only the test span keeps the mock active
    [SuppressMessage("Doppelganger", "DOPPEL006:Static mock created in an async method and kept beyond it", Justification = "What these tests show")]
    private static async Task<StaticMock<DateTime>> CreateClockAsync()
    {
        await Task.Yield();
        var clock = new StaticMock<DateTime>();
        clock.Setup(s => s.Now.Returns(LifetimeClock.FixedNow));
        return clock;
    }

    // Its own activity in its own flow, like a parallel test
    private static Task InTest(string name, Func<Task> test)
    {
        return Task.Run(RunAsync, TestContext.Current.CancellationToken);

        async Task RunAsync()
        {
            using var activity = _platform.StartActivity(name, ActivityKind.Internal, default(ActivityContext), [new("test.case.name", name)]);
            Assert.NotNull(activity);
            await test().ConfigureAwait(true);
        }
    }
}
