using Microsoft.CodeAnalysis;

namespace SourceGeneration;

/// <summary>
/// Whether the isolation package (Simulacra.Isolation, directly or through Doppelganger.Isolation) is referenced. With it, members
/// a simulacrum can't override are hooked by a profiler instead, so non-virtual members and sealed classes can be mocked.
/// Both generators and the analyzer check it the same way.
/// </summary>
internal static class Isolation
{
    public const string HooksTypeName = "Simulacra.Isolation.SimulacrumHooks";

    // The one Doppelganger name left in Simulacra's rules: SIMULACRA003 points Doppelganger users to it. See "The
    // package name in SIMULACRA003" in docs/design/simulacra-split.md for removing it when Simulacra moves out
    public const string PackageName = "Doppelganger.Isolation";

    public static bool IsReferenced(Compilation compilation) => compilation.GetTypeByMetadataName(HooksTypeName) is not null;
}
