namespace Doppelganger.Isolation.Target;

/// <summary>
/// A type argument for the generic members, with a derived one, so a test sees which instantiation a setup matches.
/// </summary>
public class Template(string name)
{
    public string Name { get; } = name;
}
