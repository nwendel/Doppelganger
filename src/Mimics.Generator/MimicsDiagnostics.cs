using Microsoft.CodeAnalysis;

namespace Mimics.Generator;

internal static class MimicsDiagnostics
{
    private const string _category = "Mimics";

    public static readonly DiagnosticDescriptor UnsupportedMember = new(
        id: "MIMICS001",
        title: "Interface member cannot be mimicked",
        messageFormat: "Cannot generate a mimic for '{0}' because member '{1}' is not supported: {2}",
        category: _category,
        defaultSeverity: DiagnosticSeverity.Error,
        isEnabledByDefault: true);

    public static readonly DiagnosticDescriptor InaccessibleInterface = new(
        id: "MIMICS002",
        title: "Interface is not accessible",
        messageFormat: "Cannot generate a mimic for '{0}' because it is not accessible from this assembly",
        category: _category,
        defaultSeverity: DiagnosticSeverity.Error,
        isEnabledByDefault: true);
}
