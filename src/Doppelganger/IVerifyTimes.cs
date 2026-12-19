namespace Doppelganger;

/// <summary>
/// The counts <c>Verify</c> takes, such as <c>Verify(c =&gt; c.Status(), t =&gt; t.AtLeast(3))</c>.
/// </summary>
public interface IVerifyTimes : ISetupTimes
{
    /// <summary>
    /// Gets no calls.
    /// </summary>
    Times Never { get; }

    /// <summary>
    /// <paramref name="count"/> calls or more.
    /// </summary>
    Times AtLeast(int count);

    /// <summary>
    /// <paramref name="count"/> calls or fewer.
    /// </summary>
    Times AtMost(int count);
}
