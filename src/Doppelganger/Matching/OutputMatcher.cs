namespace Doppelganger.Matching;

// Matches anything; the setup assigns Value
internal sealed class OutputMatcher(object? value) : IArgumentMatcher
{
    public object? Value { get; } = value;

    public bool Matches(object? argument) => true;

    public override string ToString() => $"out {Formatting.Value(Value)}";
}
