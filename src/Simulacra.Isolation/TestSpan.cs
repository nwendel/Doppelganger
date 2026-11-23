using System.Diagnostics;

namespace Simulacra.Isolation;

/// <summary>
/// The test the code is running in, when the test platform says so: Microsoft.Testing.Platform runs each test of a
/// framework that uses its <c>TestExecution</c> API (MSTest 4.5 and later) inside an <see cref="Activity"/> of its own,
/// which stays <see cref="Activity.Current"/> in the test class constructor, its initialize and cleanup methods, the
/// test, and the work they start and await.
/// </summary>
/// <remarks>
/// The platform only creates these activities when its diagnostics are on (the Microsoft.Testing.Extensions.OpenTelemetry
/// package, registered with <c>AddTestingPlatformDiagnostics</c>) and something listens to its activity source. <see cref="Listen"/>
/// is that listener: it asks for the activities without recording them, so they reach no exporter that didn't ask for
/// them. With xUnit, NUnit, TUnit, VSTest, or without the diagnostics, there is no test span and scopes fall back to
/// the async flow.
/// </remarks>
internal static class TestSpan
{
    /// <summary>The activity source of Microsoft.Testing.Platform.</summary>
    public const string SourceName = "Microsoft.Testing.Platform";

    /// <summary>The OpenTelemetry semantic convention tag the platform puts on the span of each test.</summary>
    public const string TestNameTag = "test.case.name";

    // Kept for the life of the process: disposing it would stop the listening
    private static ActivityListener? _listener;

    /// <summary>
    /// Gets the span of the test the calling code runs in, or <see langword="null"/> outside a test, or when the platform
    /// does not provide one.
    /// </summary>
    public static Activity? Current
    {
        get
        {
            for (var activity = Activity.Current; activity is not null; activity = activity.Parent)
            {
                if (activity.Source.Name == SourceName && activity.GetTagItem(TestNameTag) is not null)
                {
                    return activity;
                }
            }

            return null;
        }
    }

    /// <summary>
    /// Starts listening to the platform's activity source, once. It has to happen before the tests start, since the
    /// platform decides whether to create a test's activity when the test starts: the startup hook calls it.
    /// </summary>
    public static void Listen()
    {
        var listener = new ActivityListener
        {
            ShouldListenTo = static source => source.Name == SourceName,
            Sample = static (ref _) => ActivitySamplingResult.PropagationData,
            SampleUsingParentId = static (ref _) => ActivitySamplingResult.PropagationData,
        };

        if (Interlocked.CompareExchange(ref _listener, listener, null) is not null)
        {
            listener.Dispose();
            return;
        }

        ActivitySource.AddActivityListener(listener);
    }
}
