namespace Doppelganger;

/// <summary>
/// The counts a setup step takes, such as <c>Returns(503, t =&gt; t.Exactly(3))</c>.
/// </summary>
public interface ISetupTimes : IFluentInterface
{
    /// <summary>
    /// Gets one call.
    /// </summary>
    Times Once { get; }

    /// <summary>
    /// Exactly <paramref name="count"/> calls.
    /// </summary>
    Times Exactly(int count);
}
