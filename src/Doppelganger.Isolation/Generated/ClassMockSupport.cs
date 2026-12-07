using System.ComponentModel;
using Simulacra.Isolation;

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
    public static void Register() => MockCore.Creating = Create;

    internal static object Create(Type mocked, Func<object> create)
    {
        try
        {
            return create();
        }
        catch (IsolationException ex)
        {
            throw new MockException($"Mock<{mocked.Name}> can't be created. {ex.Message}", ex);
        }
    }
}
