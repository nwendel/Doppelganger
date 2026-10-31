namespace Simulacra;

public class SimulacrumException : Exception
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
