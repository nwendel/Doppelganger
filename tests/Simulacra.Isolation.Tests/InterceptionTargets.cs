using System.Reflection.Metadata;
using System.Runtime.CompilerServices;
using Doppelganger.Isolation.Target;

namespace Simulacra.Isolation.Tests;

// With Hot Reload on, a method can only be hooked before it first runs. Mocks hook theirs from generated module
// initializers; InterceptionTests hooks methods by hand when a test is already running, so they are hooked here first.
// Without Hot Reload they are left alone, so those tests still hook methods that have run.
internal static class InterceptionTargets
{
    [ModuleInitializer]
    internal static void Hook()
    {
        if (MetadataUpdater.IsSupported)
        {
            SimulacrumHooks.Prepare(static () =>
            [
                typeof(Calculator).GetMethod(nameof(Calculator.Add))!,
                typeof(Calculator).GetMethod(nameof(Calculator.Describe))!,
                typeof(Calculator).GetMethod(nameof(Calculator.Reset))!,
                typeof(ItemCache<string>).GetMethod(nameof(ItemCache<string>.Get))!,
            ]);
        }
    }
}
