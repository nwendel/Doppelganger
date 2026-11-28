#pragma warning disable CA1050 // The runtime only looks for a type named StartupHook outside any namespace

// Runs before the test host's Main, via STARTUP_HOOKS in runtimeconfig.json
internal static class StartupHook
{
    public static void Initialize()
    {
        // Must listen before tests start so each test gets the span that scopes static mocks
        Simulacra.Isolation.TestSpan.Listen();
        Simulacra.Isolation.ProfilerBridge.Attach();
    }
}
