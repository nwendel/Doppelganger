namespace Doppelganger;

/// <summary>
/// How many times a call is expected, used by <c>Verify</c>.
/// </summary>
public sealed class Times
{
    private readonly int _min;
    private readonly int _max;
    private readonly string _description;

    private Times(int min, int max, string description)
    {
        _min = min;
        _max = max;
        _description = description;
    }

    public static Times Never { get; } = new(0, 0, "never");

    public static Times Once { get; } = new(1, 1, "exactly once");

    public static Times Exactly(int count)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(count);
        return new(count, count, $"exactly {Format(count)}");
    }

    public static Times AtLeast(int count)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(count);
        return new(count, int.MaxValue, $"at least {Format(count)}");
    }

    public static Times AtMost(int count)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(count);
        return new(0, count, $"at most {Format(count)}");
    }

    internal bool Matches(int count) => count >= _min && count <= _max;

    public override string ToString() => _description;

    internal static string Format(int count) => count == 1 ? "once" : $"{count} times";
}
