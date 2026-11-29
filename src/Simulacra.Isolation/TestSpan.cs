using System.Diagnostics;

namespace Simulacra.Isolation;

// Microsoft.Testing.Platform runs each test of a framework using its TestExecution API (MSTest 4.5+) in its own
// Activity, which stays current through the constructor, init, test and cleanup. The platform only creates them with
// diagnostics on (Microsoft.Testing.Extensions.OpenTelemetry) and a listener present. Listen() is that listener; it
// doesn't record, so nothing reaches exporters.
// With xUnit, NUnit, TUnit, VSTest, or without diagnostics, there's no span: see RunningTest for what's used instead.
internal static class TestSpan
{
    public const string SourceName = "Microsoft.Testing.Platform";

    // OpenTelemetry semantic convention
    public const string TestNameTag = "test.case.name";

    // Kept for the process lifetime; disposing it stops listening
    private static ActivityListener? _listener;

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

    // Must run before tests start: the platform decides whether to create a test's activity when it starts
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
