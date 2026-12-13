using Microsoft.CodeAnalysis;

namespace SourceGeneration;

// Build targets pass settings to the generators as [AssemblyMetadata] on the compilation's assembly, which keeps every
// rule a function of the Compilation
internal static class AssemblyMetadata
{
    public static string? Get(Compilation compilation, string key)
        => compilation.Assembly.GetAttributes()
            .Where(static a => a.AttributeClass?.ToDisplayString() == "System.Reflection.AssemblyMetadataAttribute")
            .Where(a => a.ConstructorArguments.Length == 2 && a.ConstructorArguments[0].Value is string k && k == key)
            .Select(static a => a.ConstructorArguments[1].Value as string)
            .LastOrDefault();
}
