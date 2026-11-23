namespace Doppelganger.Generators;

/// <summary>
/// A method. <paramref name="Member"/> names it in messages, <paramref name="Result"/> is the setup's result type, or
/// null when the method returns nothing or a plain task, and <paramref name="ResultKind"/> is Value, Task or ValueTask.
/// <paramref name="Oblivious"/> is true for a method declared in a nullable-oblivious context.
/// </summary>
internal sealed record MethodModel(
    string Name,
    string Member,
    string TypeParameters,
    IReadOnlyList<ParameterModel> Parameters,
    string Constraints,
    string? Result,
    string Callback,
    string ResultKind,
    bool Oblivious)
{
    public string Kind { get; } = "method";
}
