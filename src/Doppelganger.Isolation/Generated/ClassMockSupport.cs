using System.ComponentModel;

namespace Doppelganger.Generated;

/// <summary>
/// Called by a generated module initializer, before any test runs. Not meant to be used directly.
/// </summary>
[EditorBrowsable(EditorBrowsableState.Never)]
public static class ClassMockSupport
{
    /// <summary>
    /// Makes a class mock that needs the profiler throw a <see cref="MockException"/> when it isn't working.
    /// </summary>
    public static void Register() => IsolationHooks.Install();
}
