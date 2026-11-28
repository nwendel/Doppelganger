using Microsoft.CodeAnalysis;

namespace Doppelganger.Generators;

// Namespace is empty for the global namespace
internal sealed record StaticClassInfo(string Namespace, string Name, string Type)
{
    public string MockName => Name + StaticClassMocks.Suffix;

    public string FullName => Namespace.Length == 0 ? Name : Namespace + "." + Name;

    public string FullMockName => Namespace.Length == 0 ? MockName : Namespace + "." + MockName;

    public static StaticClassInfo From(INamedTypeSymbol type)
        => new(
            type.ContainingNamespace is { IsGlobalNamespace: false } @namespace ? @namespace.ToDisplayString() : string.Empty,
            type.Name,
            type.ToDisplayString(SymbolDisplayFormat.FullyQualifiedFormat));

    public static string GetFullName(INamespaceSymbol? @namespace, string name)
        => @namespace is { IsGlobalNamespace: false } ? @namespace.ToDisplayString() + "." + name : name;
}
