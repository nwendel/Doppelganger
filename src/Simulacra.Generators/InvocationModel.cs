namespace Simulacra.Generators;

// OutParameters are skip-initialized before the call; Outputs are assigned from the result after it. ReturnType is null
// for void.
internal sealed record InvocationModel(
    string MethodInfo,
    string Arguments,
    IReadOnlyList<string> OutParameters,
    IReadOnlyList<OutputModel> Outputs,
    string? ReturnType)
{
    // Delegate field for the class's own implementation, if the override has one
    public string? Original { get; init; }
}
