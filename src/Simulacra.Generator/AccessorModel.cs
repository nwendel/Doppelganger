namespace Simulacra.Generator;

/// <summary>
/// One accessor: get, set, init, add or remove.
/// </summary>
internal sealed record AccessorModel(string Keyword, InvocationModel Invocation);
