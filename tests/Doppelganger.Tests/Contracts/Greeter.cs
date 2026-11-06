namespace Doppelganger.Tests.Contracts;

/// <summary>
/// A class whose constructor calls one of its virtual members.
/// </summary>
public class Greeter
{
    [System.Diagnostics.CodeAnalysis.SuppressMessage("Usage", "CA2214:Do not call overridable methods in constructors", Justification = "The tests cover a mock whose constructor makes a virtual call.")]
    public Greeter(string name)
    {
        Greeting = Hello(name);
    }

    public string? Greeting { get; }

    public virtual string Hello(string name) => $"Hello {name}";
}
