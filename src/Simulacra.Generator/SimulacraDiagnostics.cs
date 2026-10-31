using Microsoft.CodeAnalysis;

namespace Simulacra.Generator;

internal static class SimulacraDiagnostics
{
    private const string _category = "Simulacra";

    public static readonly DiagnosticDescriptor UnsupportedMember = new(
        id: "SIMULACRA001",
        title: "Interface member cannot be simulated",
        messageFormat: "Cannot generate a simulacrum for '{0}' because member '{1}' is not supported: {2}",
        category: _category,
        defaultSeverity: DiagnosticSeverity.Error,
        isEnabledByDefault: true);

    public static readonly DiagnosticDescriptor UnsupportedType = new(
        id: "SIMULACRA003",
        title: "Type cannot be simulated",
        messageFormat: "Cannot generate a simulacrum: {0}",
        category: _category,
        defaultSeverity: DiagnosticSeverity.Error,
        isEnabledByDefault: true,
        description: "Simulacra generates simulacra for interfaces and for a single delegate type. Any other type argument of a [SimulacrumGenerator] method, such as a class or a struct, would fail when the simulacrum is created.");

    public static readonly DiagnosticDescriptor UnmarkedTypeParameter = new(
        id: "SIMULACRA004",
        title: "Type parameter passed from a method that is not a simulacrum generator",
        messageFormat: "{0}",
        category: _category,
        defaultSeverity: DiagnosticSeverity.Error,
        isEnabledByDefault: true,
        description: "A [SimulacrumGenerator] method called with a type parameter gets no simulacrum at that call. The simulacrum is generated where the type parameter is given a concrete type, which the generator only sees when the method that passes it along is a [SimulacrumGenerator] method too.");

    public static readonly DiagnosticDescriptor InaccessibleInterface = new(
        id: "SIMULACRA002",
        title: "Interface is not accessible",
        messageFormat: "Cannot generate a simulacrum for '{0}' because it is not accessible from this assembly",
        category: _category,
        defaultSeverity: DiagnosticSeverity.Error,
        isEnabledByDefault: true);
}
