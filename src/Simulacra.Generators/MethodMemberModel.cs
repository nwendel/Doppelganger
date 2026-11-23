namespace Simulacra.Generators;

/// <summary>
/// An explicitly implemented interface method, or an override of a class method. <paramref name="Parameters"/> is the
/// formatted parameter list, and <paramref name="ReturnAttributes"/> are the attributes to repeat on its return value,
/// each followed by a space.
/// </summary>
internal sealed record MethodMemberModel(
    string ReturnAttributes,
    string ReturnType,
    string Interface,
    string Name,
    string TypeParameters,
    string Parameters,
    string Constraints,
    InvocationModel Invocation)
{
    public string Kind { get; } = "method";

    /// <summary>
    /// The modifiers before the return type, each followed by a space: <c>public override </c> for an override, empty for
    /// an explicit implementation.
    /// </summary>
    public string Modifiers { get; init; } = string.Empty;
}
