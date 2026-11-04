namespace Doppelganger.Tests.Contracts;

/// <summary>
/// An abstract class with a constructor argument, abstract and virtual members, and non-virtual members that run real code.
/// </summary>
public abstract class Shape
{
    protected Shape(string name)
    {
        Name = name;
    }

    public string Name { get; }

    public abstract double Area();

    public virtual string Describe() => $"{Name} with area {Area()}";

    // Non-virtual: always runs this code, which calls the mocked members
    public string Summary() => $"{Name}: {Area()}";

    public int SeedValue() => Seed();

    // Abstract and protected: overridden, as it must be, but has no setup member
    protected abstract int Seed();
}
