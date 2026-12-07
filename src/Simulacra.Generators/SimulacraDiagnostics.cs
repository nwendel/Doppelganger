using Microsoft.CodeAnalysis;

namespace Simulacra.Generators;

internal static class SimulacraDiagnostics
{
    private const string _category = "Simulacra";

    public static readonly DiagnosticDescriptor UnsupportedMember = new(
        id: "SIMULACRA001",
        title: "Member cannot be simulated",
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
        description: "Simulacra generates simulacra for interfaces, for a single delegate type and for a single class that can be derived from. Any other type argument of a [SimulacrumGenerator] method, such as a sealed or static class, a record or a struct, would fail when the simulacrum is created.");

    public static readonly DiagnosticDescriptor NoCallableConstructor = new(
        id: "SIMULACRA005",
        title: "Class has no constructor a simulacrum can call",
        messageFormat: "Cannot generate a simulacrum for '{0}' because it has no constructor that a class derived from it in this assembly can call; {1}",
        category: _category,
        defaultSeverity: DiagnosticSeverity.Error,
        isEnabledByDefault: true,
        description: "A simulacrum of a class derives from it, so it needs a public or protected constructor, or an internal or private protected one in the same assembly or one that grants [InternalsVisibleTo] to it. Constructors with ref, out or ref struct parameters can't be called with boxed arguments, so they don't count.");

    public static readonly DiagnosticDescriptor NoConstructorArguments = new(
        id: "SIMULACRA006",
        title: "Class is created without naming a constructor",
        messageFormat: "Cannot generate a simulacrum for '{0}' at '{1}': a class is created by choosing one of its constructors, its parameterless one included, as in new Mock<{2}>(x => x.New(...)) or Simulacrum.Create<{2}>(constructor, ...)",
        category: _category,
        defaultSeverity: DiagnosticSeverity.Error,
        isEnabledByDefault: true,
        description: "A simulacrum of a class runs one of the class's constructors, which is always named explicitly, so that creating one reads as creating a class. Only [SimulacrumGenerator] methods marked with ConstructorArguments = true, which pass a constructor and its arguments, create classes. With the isolation package, any [SimulacrumGenerator] method creates a class, without running a constructor.");

    public static readonly DiagnosticDescriptor UnmarkedTypeParameter = new(
        id: "SIMULACRA004",
        title: "Type parameter passed from a method that is not a simulacrum generator",
        messageFormat: "{0}",
        category: _category,
        defaultSeverity: DiagnosticSeverity.Error,
        isEnabledByDefault: true,
        description: "A [SimulacrumGenerator] method called with a type parameter gets no simulacrum at that call. The simulacrum is generated where the type parameter is given a concrete type, which the generator only sees when the method that passes it along is a [SimulacrumGenerator] method too.");

    public static readonly DiagnosticDescriptor InaccessibleType = new(
        id: "SIMULACRA002",
        title: "Type is not accessible",
        messageFormat: "Cannot generate a simulacrum for '{0}' because it is not accessible from this assembly",
        category: _category,
        defaultSeverity: DiagnosticSeverity.Error,
        isEnabledByDefault: true);

    public static readonly DiagnosticDescriptor NotABehavior = new(
        id: "SIMULACRA007",
        title: "Generator attribute is not a behavior",
        messageFormat: "'{0}' is marked [SimulacrumGenerator] but doesn't implement Simulacra.ISimulacrumBehavior, so '{1}' can't be intercepted through it",
        category: _category,
        defaultSeverity: DiagnosticSeverity.Error,
        isEnabledByDefault: true,
        description: "An attribute class marked [SimulacrumGenerator] has every method that carries it intercepted, and each call runs through the method's instance of the attribute, so the attribute must be a behavior.");

    public static readonly DiagnosticDescriptor IsolationNotReferenced = new(
        id: "SIMULACRA008",
        title: "Interception needs Simulacra.Isolation",
        messageFormat: "'{0}' is intercepted through [{1}], which needs the isolation profiler: reference the Simulacra.Isolation package",
        category: _category,
        defaultSeverity: DiagnosticSeverity.Error,
        isEnabledByDefault: true,
        description: "Methods that carry an attribute marked [SimulacrumGenerator] are rewritten at startup by the isolation profiler, which comes with the Simulacra.Isolation package.");

    public static readonly DiagnosticDescriptor MethodNotInterceptable = new(
        id: "SIMULACRA009",
        title: "Method cannot be intercepted",
        messageFormat: "'{0}' can't be intercepted through [{1}]: {2}",
        category: _category,
        defaultSeverity: DiagnosticSeverity.Error,
        isEnabledByDefault: true,
        description: "Only methods with a body can be intercepted, outside generic types, whose arguments and result can be boxed, of types the generated code can name.");
}
