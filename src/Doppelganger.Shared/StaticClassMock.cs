using Microsoft.CodeAnalysis;

namespace SourceGeneration;

/// <summary>
/// One <c>[assembly: StaticMock(typeof(...))]</c>: the static class, the name of its mock class, and the attribute.
/// <see cref="Problem"/> says why it can't be generated, or is null.
/// </summary>
internal sealed class StaticClassMock(INamedTypeSymbol? type, string name, AttributeData attribute, StaticClassMockProblem? problem)
{
    public INamedTypeSymbol? Type { get; } = type;

    public string Name { get; } = name;

    public AttributeData Attribute { get; } = attribute;

    public StaticClassMockProblem? Problem { get; } = problem;
}

/// <summary>
/// Why a declared static class mock can't be generated.
/// </summary>
internal enum StaticClassMockProblem
{
    /// <summary>The attribute doesn't name a type.</summary>
    NotAType,

    /// <summary>The type isn't a static class, so it can be a type argument and uses <c>StaticMock&lt;T&gt;</c>.</summary>
    NotStatic,

    /// <summary>The static class is generic, or nested in a generic type.</summary>
    Generic,

    /// <summary>The test project can't access the static class.</summary>
    Inaccessible,

    /// <summary>The mock class name isn't a valid identifier.</summary>
    InvalidName,

    /// <summary>An earlier declaration already uses the mock class name for another class.</summary>
    DuplicateName,

    /// <summary>An earlier declaration already generates this class's mock under the same name; not an error.</summary>
    Repeated,

    /// <summary>An earlier declaration already generates this class's mock under another name.</summary>
    DuplicateType,
}
