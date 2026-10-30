namespace Doppelganger.Matching;

internal sealed class ValueMatcher(object? value) : IArgumentMatcher
{
    public object? Value { get; } = value;

    public bool Matches(object? argument) => Equals(Value, argument);

    public override string ToString() => Formatting.Value(Value);
}
