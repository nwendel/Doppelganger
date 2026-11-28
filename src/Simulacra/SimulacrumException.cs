namespace Simulacra;

/// <summary>
/// Thrown when no simulacrum was generated for a type, or a generated simulacrum is out of sync with its class.
/// </summary>
public sealed class SimulacrumException : Exception
{
    public SimulacrumException()
    {
    }

    public SimulacrumException(string message)
        : base(message)
    {
    }

    public SimulacrumException(string message, Exception innerException)
        : base(message, innerException)
    {
    }
}
