namespace Doppelganger.Matching;

/// <summary>
/// Matches values not equal to <see cref="Value"/>, by the same equality as <see cref="ValueMatcher"/>.
/// </summary>
internal sealed class NotMatcher(object? value) : IArgumentMatcher
{
    private readonly ValueMatcher _value = new(value);

    public object? Value => _value.Value;

    public bool Matches(object? argument) => !_value.Matches(argument);

    public override string ToString() => $"Not({_value})";
}
