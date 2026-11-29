using Doppelganger.Isolation.Target.Shapes;

namespace Doppelganger.Isolation.Target;

/// <summary>
/// Calls the extension methods of <see cref="ShapeExtensions"/> on the shape it is given.
/// </summary>
public class ShapeReport
{
    public string Describe(IShape shape, string prefix) => shape.Describe(prefix);

    public string Label(IShape shape)
    {
        ArgumentNullException.ThrowIfNull(shape);
        return shape.Label;
    }

    public string? TryDescribe(IShape shape, string prefix) => shape.TryDescribe(prefix, out var description) ? description : null;

    public double Grow(IShape shape, double size)
    {
        ArgumentNullException.ThrowIfNull(shape);
        shape.Grow(ref size);
        return size;
    }

    public double Scaled(IShape shape, double factor)
    {
        ArgumentNullException.ThrowIfNull(shape);
        return shape.Scaled(factor);
    }
}
