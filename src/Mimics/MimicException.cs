namespace Mimics;

public class MimicException : Exception
{
    public MimicException()
    {
    }

    public MimicException(string message)
        : base(message)
    {
    }

    public MimicException(string message, Exception innerException)
        : base(message, innerException)
    {
    }
}
