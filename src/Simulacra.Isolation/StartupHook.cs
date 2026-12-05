#pragma warning disable CA1050 // The runtime only looks for a type named StartupHook outside any namespace

// Runs before the test host's Main, via STARTUP_HOOKS in runtimeconfig.json
internal static class StartupHook
{
    public static void Initialize()
    {
        var log = Simulacra.Isolation.StartupLog.Open();

        // Must listen before tests start so each test gets the span that scopes static mocks
        Simulacra.Isolation.TestSpan.Listen();
        log?.Write("Listening for test spans");

        Simulacra.Isolation.ProfilerBridge.Attach(log);
        log?.Write(Simulacra.Isolation.ProfilerBridge.AttachFailure ?? "Startup hook done");
        log?.Follow();
    }
}
