using System.Diagnostics;
using System.Diagnostics.CodeAnalysis;

namespace Doppelganger.Isolation.Tests;

// Microsoft.Testing.Platform runs each MSTest test inside an activity of its own, with the platform's diagnostics on.
// xUnit doesn't, so these tests start the activities themselves, the way the platform's TestExecution.Run does: from
// the platform's source, tagged with the test's name, current for the whole test
public sealed class StaticMockInATestSpanTests
{
    private static readonly ActivitySource _platform = new("Microsoft.Testing.Platform");

    [Fact]
    public Task Is_active_in_the_test_after_the_async_method_that_created_it_returns()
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
    public async Task Is_not_active_in_another_test()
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
    public Task Is_only_active_in_its_async_flow_outside_a_test_span()
    {
        return Task.Run(CreateAndCheckAsync, TestContext.Current.CancellationToken);

        static async Task CreateAndCheckAsync()
        {
            using var clock = await CreateClockAsync().ConfigureAwait(true);

            Assert.NotEqual(LifetimeClock.FixedNow, LifetimeClock.Stamp());
        }
    }

    // An async method's AsyncLocal changes end when it returns: only the test span keeps the mock active after it
    [SuppressMessage("Doppelganger", "DOPPEL006:Static mock created in an async method and kept beyond it", Justification = "What these tests show")]
    private static async Task<StaticMock<DateTime>> CreateClockAsync()
    {
        await Task.Yield();
        var clock = new StaticMock<DateTime>();
        clock.Setup(s => s.Now.Returns(LifetimeClock.FixedNow));
        return clock;
    }

    // A test of its own: its activity is current in a flow of its own, as for parallel tests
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
