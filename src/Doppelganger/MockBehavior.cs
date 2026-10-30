namespace Doppelganger;

/// <summary>
/// How a mock handles calls that have no setup.
/// </summary>
public enum MockBehavior
{
    /// <summary>
    /// Calls without a setup return default values. Properties remember the values they are set to.
    /// </summary>
    Loose,

    /// <summary>
    /// Calls without a setup throw a <see cref="MockException"/>.
    /// </summary>
    Strict,
}
