#pragma warning disable CA1050 // The runtime only looks for a type named StartupHook outside any namespace

// Runs before the app's Main, via STARTUP_HOOKS in runtimeconfig.json
internal static class StartupHook
{
    public static void Initialize()
    {
        Simulacra.Isolation.ProfilerBridge.Attach();
        Simulacra.Isolation.StartupInitializers.Run();
    }
}
