namespace Simulacra.Generators;

internal sealed record AccessorModel(string Keyword, InvocationModel Invocation)
{
    // Only when it differs from the property's, followed by a space
    public string Modifiers { get; init; } = string.Empty;
}
