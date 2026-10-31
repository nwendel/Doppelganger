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

    public static readonly DiagnosticDescriptor MatcherOutsideLambda = new(
        id: "DOPPEL002",
        title: "Matcher used outside a Setup or Verify lambda",
        messageFormat: "It.{0} only works as an argument of the mock's members in a Setup or Verify lambda; elsewhere it returns a placeholder",
        category: _category,
        defaultSeverity: DiagnosticSeverity.Warning,
        isEnabledByDefault: true,
        description: "A matcher returns default and is paired with the argument it is passed as by the next setup member call. Outside a Setup or Verify lambda it is a plain default value, and it can be paired with the wrong call.");

    private const string _category = "Doppelganger";
}
