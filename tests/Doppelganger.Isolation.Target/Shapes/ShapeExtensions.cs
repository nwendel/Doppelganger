namespace Doppelganger.Isolation.Target.Shapes;

/// <summary>
/// A classic extension method and a C# 14 extension block, which mocks of <see cref="IShape"/> can set up. The tests
/// don't import this namespace: only <see cref="ShapeReport"/>, the code under test, calls them.
/// </summary>
public static class ShapeExtensions
{
    public static string Describe(this IShape shape, string prefix)
    {
        ArgumentNullException.ThrowIfNull(shape);
        return $"{prefix} {shape.Name}";
    }

    extension(IShape shape)
    {
        public string Label => "Shape " + shape.Name;

        public double Scaled(double factor) => shape.Area() * factor;
    }
}
