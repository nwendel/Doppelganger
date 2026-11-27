using Microsoft.CodeAnalysis;

namespace Doppelganger.Generators;

/// <summary>
/// A static class that gets a mock class: its namespace, empty for the global namespace, its name, and its fully
/// qualified name for generated code.
/// </summary>
internal sealed record StaticClassInfo(string Namespace, string Name, string Type)
{
    /// <summary>The name of the mock class, such as <c>FileStaticMock</c>.</summary>
    public string MockName => Name + StaticClassMocks.Suffix;

    /// <summary>The class's full name, such as <c>System.IO.File</c>.</summary>
    public string FullName => Namespace.Length == 0 ? Name : Namespace + "." + Name;

    /// <summary>The mock class's full name, such as <c>System.IO.FileStaticMock</c>.</summary>
    public string FullMockName => Namespace.Length == 0 ? MockName : Namespace + "." + MockName;

    public static StaticClassInfo From(INamedTypeSymbol type)
        => new(
            type.ContainingNamespace is { IsGlobalNamespace: false } @namespace ? @namespace.ToDisplayString() : string.Empty,
            type.Name,
            type.ToDisplayString(SymbolDisplayFormat.FullyQualifiedFormat));

    public static string GetFullName(INamespaceSymbol? @namespace, string name)
        => @namespace is { IsGlobalNamespace: false } ? @namespace.ToDisplayString() + "." + name : name;
}
