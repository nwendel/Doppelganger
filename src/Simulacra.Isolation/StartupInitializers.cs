using System.Reflection;

namespace Simulacra.Isolation;

// Libraries built on Simulacra.Isolation that need to run before the app does name a type in the entry assembly, as
// [AssemblyMetadata("Simulacra.Isolation.Startup", "Namespace.Type, Assembly")]; its static Initialize() runs right after
// the profiler attaches
internal static class StartupInitializers
{
    private const string _key = "Simulacra.Isolation.Startup";

    public static void Run()
    {
        if (Assembly.GetEntryAssembly() is not { } entry)
        {
            return;
        }

        foreach (var metadata in entry.GetCustomAttributes<AssemblyMetadataAttribute>().Where(static m => m.Key == _key))
        {
            try
            {
                Type.GetType(metadata.Value!, throwOnError: false)
                    ?.GetMethod("Initialize", BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Static, Type.EmptyTypes)
                    ?.Invoke(null, null);
            }
#pragma warning disable CA1031 // A failing startup hook would stop the app before it starts
            catch (Exception)
#pragma warning restore CA1031
            {
            }
        }
    }
}
