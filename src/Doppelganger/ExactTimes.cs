namespace Doppelganger;

/// <summary>
/// An exact number of calls, as <see cref="Times.Once"/> and <see cref="Times.Exactly"/> return, which counted setup steps
/// such as <c>Returns(503, Times.Exactly(2))</c> take.
/// </summary>
public sealed class ExactTimes : Times
{
    internal ExactTimes(int count)
        : base(count, count, $"exactly {Format(count)}")
    {
    }

    // A step answers at least one call
    internal static int Count(ExactTimes times)
    {
        ArgumentNullException.ThrowIfNull(times);
        if (times.Min < 1)
        {
            throw new MockException($"A setup step is counted once or an exact number of times, at least one, not {times}.");
        }

        return times.Min;
    }
}
