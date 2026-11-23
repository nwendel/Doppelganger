namespace Simulacra.Generators;

/// <summary>
/// A call forwarded to the pipeline. <paramref name="ReturnType"/> is null when the member returns nothing.
/// </summary>
/// <param name="MethodInfo">An expression for the reflected interface method.</param>
/// <param name="Arguments">The argument list, as passed to the invocation.</param>
/// <param name="OutParameters">The out parameters, which are skipped-initialized before the call.</param>
/// <param name="Outputs">The ref and out parameters, assigned from the result after the call.</param>
/// <param name="ReturnType">The member's return type.</param>
internal sealed record InvocationModel(
    string MethodInfo,
    string Arguments,
    IReadOnlyList<string> OutParameters,
    IReadOnlyList<OutputModel> Outputs,
    string? ReturnType)
{
    /// <summary>
    /// The field holding the delegate that runs the class's own implementation, for an override that has one.
    /// </summary>
    public string? Original { get; init; }
}
