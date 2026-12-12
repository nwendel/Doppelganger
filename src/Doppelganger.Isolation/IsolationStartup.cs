namespace Doppelganger;

// Run by Simulacra.Isolation's startup hook, before the test framework starts: Doppelganger.Isolation's build targets
// name it in the test assembly
internal static class IsolationStartup
{
    // The platform decides whether to create a test's span when the test starts, so this must listen before
    public static void Initialize() => TestSpan.Listen();
}
