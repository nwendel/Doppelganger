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

    public const string PackageName = "Doppelganger.Isolation";

    public static bool IsReferenced(Compilation compilation) => compilation.GetTypeByMetadataName(HooksTypeName) is not null;
}
