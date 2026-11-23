namespace Simulacra.Generators;

/// <summary>
/// One accessor: get, set, init, add or remove.
/// </summary>
internal sealed record AccessorModel(string Keyword, InvocationModel Invocation)
{
    /// <summary>
    /// The accessibility of an overridden accessor that differs from its property's, followed by a space, or empty.
    /// </summary>
    public string Modifiers { get; init; } = string.Empty;
}
