namespace Doppelganger;

/// <summary>
/// Thrown when a verification fails, when a strict mock gets a call without a setup, or when a setup is invalid.
/// </summary>
public sealed class MockException : Exception
{
    public MockException()
    {
    }

    public MockException(string message)
        : base(message)
    {
    }

    public MockException(string message, Exception innerException)
        : base(message, innerException)
    {
    }
}
