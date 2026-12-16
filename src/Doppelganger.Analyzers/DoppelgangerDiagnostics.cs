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

    public static readonly DiagnosticDescriptor StaticClassAsTypeArgument = new(
        id: "DOPPEL003",
        title: "StaticMock<T> of a static class",
        messageFormat: "{0} is a static class, which can't be a type argument; use new {0}StaticMock() instead",
        category: _category,

        // CS0718 already fails the build; this only says what to write instead
        defaultSeverity: DiagnosticSeverity.Warning,
        isEnabledByDefault: true,
        description: "A static class, such as File, can't be a type argument, so StaticMock<T> can't mock it. Doppelganger.Isolation generates a mock class for it instead, such as FileStaticMock, in the class's namespace.");

    public static readonly DiagnosticDescriptor StaticMockNotDisposed = new(
        id: "DOPPEL005",
        title: "Static mock is not disposed",
        messageFormat: "{0} stays active until it is disposed, and can leak into the next test; create it with using, or dispose it",
        category: _category,
        defaultSeverity: DiagnosticSeverity.Warning,
        isEnabledByDefault: true,
        description: "A static mock replaces statics for its whole async flow until it is disposed. A synchronous test that doesn't dispose it leaves it active for the next test on the same thread.");

    public static readonly DiagnosticDescriptor StaticMockInAsyncMethod = new(
        id: "DOPPEL006",
        title: "Static mock created in an async method and kept beyond it",
        messageFormat: "{0} is created in an async method, so it is only active until that method returns; create it in the test class constructor, in the test itself, or in a method that isn't async",
        category: _category,
        defaultSeverity: DiagnosticSeverity.Warning,
        isEnabledByDefault: true,
        description: "A static mock is active in the async flow that created it. An async method's flow ends when it returns, so a mock created in one, such as an async IAsyncLifetime.InitializeAsync, and kept in a field or returned is no longer active where it is used: statics run their real code there.");

    public static readonly DiagnosticDescriptor StaticEvent = new(
        id: "DOPPEL009",
        title: "Static event in a static mock lambda",
        messageFormat: "{0} is a static event, and static mocks don't support events yet",
        category: _category,

        // The lambda already doesn't compile (CS1061); this says why the member is missing
        defaultSeverity: DiagnosticSeverity.Warning,
        isEnabledByDefault: true,
        description: "Static mocks set up and verify static methods and properties. Static events get no setup member, so a Setup or Verify lambda that names one doesn't compile.");

    public static readonly DiagnosticDescriptor DynamicArgument = new(
        id: "DOPPEL010",
        title: "Dynamic argument in a Setup or Verify lambda",
        messageFormat: "{0} is dynamic, and a dynamic argument can't call a setup member; cast it to object, or use Any<object>() instead of Any<dynamic>()",
        category: _category,

        // The lambda already doesn't compile (CS1973); this says what to write instead
        defaultSeverity: DiagnosticSeverity.Warning,
        isEnabledByDefault: true,
        description: "Setup members are generated extension members, and a call with a dynamic argument is bound at run time, which C# doesn't allow for extension members. A parameter declared dynamic is fine; only the argument's type matters.");

    private const string _category = "Doppelganger";
}
