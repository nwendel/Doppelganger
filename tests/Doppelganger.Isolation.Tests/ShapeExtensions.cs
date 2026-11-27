namespace Doppelganger.Isolation.Tests;

/// <summary>
/// A classic extension method and a C# 14 extension block, which <c>[assembly: MockExtensions]</c> lets mocks of
/// <see cref="IShape"/> set up.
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
