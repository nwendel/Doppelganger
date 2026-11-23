#pragma warning disable CA1050 // The runtime only looks for a type named StartupHook outside any namespace

/// <summary>
/// Called by the runtime before the test host's Main, through the STARTUP_HOOKS property the package's build targets
/// put in runtimeconfig.json.
/// </summary>
internal static class StartupHook
{
    public static void Initialize()
    {
        // Before the tests start, so the test platform creates the span of each test that scopes static mocks
        Simulacra.Isolation.TestSpan.Listen();
        Simulacra.Isolation.ProfilerBridge.Attach();
    }
}
