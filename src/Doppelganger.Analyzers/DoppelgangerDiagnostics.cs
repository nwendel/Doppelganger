using Microsoft.CodeAnalysis;

namespace Doppelganger.Analyzers;

internal static class DoppelgangerDiagnostics
{
    public static readonly DiagnosticDescriptor LambdaNotExpression = new(
        id: "DOPPEL001",
        title: "Setup or Verify lambda is not an expression lambda",
        messageFormat: "Pass {0} an inline expression lambda, such as b => b.Add(1, 2).Returns(3), so it makes exactly one call",
        category: _category,
        defaultSeverity: DiagnosticSeverity.Error,
        isEnabledByDefault: true,
        description: "A block bodied or stored lambda can use the mock's members more than once, which the types cannot prevent.");

    private const string _category = "Doppelganger";
}
