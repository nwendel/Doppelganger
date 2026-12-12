using Microsoft.CodeAnalysis;

namespace SourceGeneration;

// Members a simulacrum can't override are hooked by the profiler instead, once the project asks for it with the MSBuild
// property SimulacraIsolatedProxies (Doppelganger.Isolation's build targets set it), which Simulacra.Isolation's build
// targets write into the assembly as metadata. Referencing Simulacra.Isolation alone isn't enough: code under test that
// uses it for attribute interception brings it to its test project, which would change every class mock there
internal static class Isolation
{
    public const string HooksTypeName = "Simulacra.Isolation.SimulacrumHooks";

    public const string ProxiesKey = "Simulacra.Isolation.Proxies";

    // A library's build targets name the package its users reference to mock what only the profiler hooks, such as
    // Doppelganger.Isolation for Doppelganger
    public const string PackageKey = "Simulacra.Isolation.Package";

    // Whether attribute interception is available
    public static bool IsReferenced(Compilation compilation) => compilation.GetTypeByMetadataName(HooksTypeName) is not null;

    // Whether simulacra hook the members they can't override
    public static bool IsEnabled(Compilation compilation)
        => IsReferenced(compilation) && string.Equals(GetMetadata(compilation, ProxiesKey), "true", StringComparison.OrdinalIgnoreCase);

    // What to do to proxy what only the profiler hooks, for diagnostics
    public static string GetHint(Compilation compilation)
        => GetMetadata(compilation, PackageKey) is { Length: > 0 } package
            ? $"reference {package}"
            : "reference Simulacra.Isolation and set the MSBuild property SimulacraIsolatedProxies to true";

    private static string? GetMetadata(Compilation compilation, string key)
        => compilation.Assembly.GetAttributes()
            .Where(static a => a.AttributeClass?.ToDisplayString() == "System.Reflection.AssemblyMetadataAttribute")
            .Where(a => a.ConstructorArguments.Length == 2 && a.ConstructorArguments[0].Value is string k && k == key)
            .Select(static a => a.ConstructorArguments[1].Value as string)
            .LastOrDefault();
}
