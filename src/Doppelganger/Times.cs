namespace Doppelganger;

/// <summary>
/// How many times a call is expected, made by the <c>t =&gt; t.Once</c> lambdas of <c>Verify</c> and of counted setup steps.
/// </summary>
public sealed class Times
{
    private static readonly Receiver _receiver = new();

    private readonly string _description;

    private Times(int min, int max, string description)
    {
        Min = min;
        Max = max;
        _description = description;
    }

    internal int Min { get; }

    internal int Max { get; }

    public override string ToString() => _description;

    internal static Times From(Func<IVerifyTimes, Times> times)
    {
        ArgumentNullException.ThrowIfNull(times);
        return times(_receiver) ?? throw new MockException("The times lambda returned null.");
    }

    // A step takes an exact count of at least one
    internal static int Count(Func<ISetupTimes, Times> times)
    {
        ArgumentNullException.ThrowIfNull(times);
        var result = times(_receiver) ?? throw new MockException("The times lambda returned null.");
        if (result.Min != result.Max || result.Min < 1)
        {
            throw new MockException($"A setup step is counted once or an exact number of times, at least one, not {result}.");
        }

        return result.Min;
    }

    internal bool Matches(int count) => count >= Min && count <= Max;

    internal static string Format(int count) => count == 1 ? "once" : $"{count} times";

    private sealed class Receiver : IVerifyTimes
    {
        public Times Never { get; } = new(0, 0, "never");

        public Times Once { get; } = new(1, 1, "exactly once");

        public Times Exactly(int count)
        {
            ArgumentOutOfRangeException.ThrowIfNegative(count);
            return new(count, count, $"exactly {Format(count)}");
        }

        public Times AtLeast(int count)
        {
            ArgumentOutOfRangeException.ThrowIfNegative(count);
            return new(count, int.MaxValue, $"at least {Format(count)}");
        }

        public Times AtMost(int count)
        {
            ArgumentOutOfRangeException.ThrowIfNegative(count);
            return new(0, count, $"at most {Format(count)}");
        }
    }
}
