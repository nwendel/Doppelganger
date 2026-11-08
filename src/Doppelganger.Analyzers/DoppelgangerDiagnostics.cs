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
        messageFormat: "{0} only works as an argument of the mock's members in a Setup or Verify lambda; elsewhere it returns a placeholder",
        category: _category,
        defaultSeverity: DiagnosticSeverity.Warning,
        isEnabledByDefault: true,
        description: "A matcher returns default and is paired with the argument it is passed as by the next setup member call. Outside a Setup or Verify lambda it is a plain default value, and it can be paired with the wrong call.");

    public static readonly DiagnosticDescriptor UseGenericStaticMock = new(
        id: "DOPPEL003",
        title: "StaticMock attribute on a type that StaticMock<T> can mock",
        messageFormat: "{0} isn't a static class, so mock its statics with StaticMock<{0}>; [assembly: StaticMock(...)] is for static classes",
        category: _category,
        defaultSeverity: DiagnosticSeverity.Error,
        isEnabledByDefault: true,
        description: "Statics of a type that can be a type argument are mocked with StaticMock<T>. [assembly: StaticMock(typeof(...))] generates a mock class for a static class, such as File, which can't be a type argument.");

    public static readonly DiagnosticDescriptor StaticMockNotGenerated = new(
        id: "DOPPEL004",
        title: "No mock class generated for a static class",
        messageFormat: "No mock class is generated for {0}: {1}",
        category: _category,
        defaultSeverity: DiagnosticSeverity.Error,
        isEnabledByDefault: true,
        description: "[assembly: StaticMock(typeof(...))] generates a mock class for a non-generic static class that the test project can access, named after the class unless Name says otherwise.");

    private const string _category = "Doppelganger";
}
