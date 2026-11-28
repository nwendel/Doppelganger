namespace Simulacra.Generators;

// ReturnAttributes are repeated on the return value, each followed by a space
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

    // "public override " or empty for an explicit implementation
    public string Modifiers { get; init; } = string.Empty;
}
