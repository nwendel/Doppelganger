namespace Doppelganger.Generators;

// Result is null for void or a plain Task. ResultKind is Value, Task or ValueTask. Oblivious means declared in a
// nullable-oblivious context.
internal sealed record MethodModel(
    string Name,
    string Member,
    string TypeParameters,
    EquatableList<ParameterModel> Parameters,
    string Constraints,
    string? Result,
    string Callback,
    string ResultKind,
    bool Oblivious)
{
    public string Kind { get; } = "method";
}
