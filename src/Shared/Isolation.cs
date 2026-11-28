using Microsoft.CodeAnalysis;

namespace SourceGeneration;

// With the isolation package, members a simulacrum can't override are hooked by the profiler instead
internal static class Isolation
{
    public const string HooksTypeName = "Simulacra.Isolation.SimulacrumHooks";

    // SIMULACRA003 points Doppelganger users here. See docs/design/simulacra-split.md before moving Simulacra out.
    public const string PackageName = "Doppelganger.Isolation";

    public static bool IsReferenced(Compilation compilation) => compilation.GetTypeByMetadataName(HooksTypeName) is not null;
}
