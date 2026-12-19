namespace Doppelganger;

/// <summary>
/// How many times a call is expected, such as <c>Verify(c =&gt; c.Status(), Times.AtLeast(3))</c>. Counted setup steps
/// take an <see cref="ExactTimes"/>, which only <see cref="Once"/> and <see cref="Exactly"/> return.
/// </summary>
public class Times
{
    private readonly string _description;

    private protected Times(int min, int max, string description)
    {
        Min = min;
        Max = max;
        _description = description;
    }

    /// <summary>
    /// Gets no calls.
    /// </summary>
    public static Times Never { get; } = new(0, 0, "never");

    /// <summary>
    /// Gets one call.
    /// </summary>
    public static ExactTimes Once { get; } = new(1);

    internal int Min { get; }

    internal int Max { get; }

    /// <summary>
    /// Exactly <paramref name="count"/> calls.
    /// </summary>
    public static ExactTimes Exactly(int count)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(count);
        return new(count);
    }

    /// <summary>
    /// <paramref name="count"/> calls or more.
    /// </summary>
    public static Times AtLeast(int count)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(count);
        return new(count, int.MaxValue, $"at least {Format(count)}");
    }

    /// <summary>
    /// <paramref name="count"/> calls or fewer.
    /// </summary>
    public static Times AtMost(int count)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(count);
        return new(0, count, $"at most {Format(count)}");
    }

    public override string ToString() => _description;

    internal bool Matches(int count) => count >= Min && count <= Max;

    internal static string Format(int count) => count == 1 ? "once" : $"{count} times";
}
