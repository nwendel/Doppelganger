namespace Simulacra.Isolation;

/// <summary>
/// Thrown when Simulacra.Isolation can't intercept: its profiler didn't attach, Hot Reload can edit the code it would
/// rewrite, or the runtime refused a rewrite. The message says which.
/// </summary>
public sealed class IsolationException : Exception
{
    public IsolationException()
    {
    }

    public IsolationException(string message)
        : base(message)
    {
    }

    public IsolationException(string message, Exception innerException)
        : base(message, innerException)
    {
    }
}
