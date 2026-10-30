namespace Doppelganger.Matching;

/// <summary>
/// An <c>out</c> argument. It matches anything, and a setup assigns <see cref="Value"/> to it.
/// </summary>
internal sealed class OutputMatcher(object? value) : IArgumentMatcher
{
    public object? Value { get; } = value;

    public bool Matches(object? argument) => true;

    public override string ToString() => $"out {Formatting.Value(Value)}";
}
