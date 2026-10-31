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

    public static readonly DiagnosticDescriptor InaccessibleInterface = new(
        id: "SIMULACRA002",
        title: "Interface is not accessible",
        messageFormat: "Cannot generate a simulacrum for '{0}' because it is not accessible from this assembly",
        category: _category,
        defaultSeverity: DiagnosticSeverity.Error,
        isEnabledByDefault: true);
}
