namespace Doppelganger.Isolation.Target;

/// <summary>
/// A dependency the code under test creates itself, with no seam: its constructor and methods fail outside production.
/// </summary>
public class Mailer
{
    public Mailer(string host)
    {
        Host = host;
        throw new InvalidOperationException($"Can't connect to {host}");
    }

    public string Host { get; }

    public void Send(string to, string subject) => throw new InvalidOperationException($"Can't send '{subject}' to {to}");
}
