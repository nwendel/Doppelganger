namespace Doppelganger.Isolation.Target.Shapes;

/// <summary>
/// Extension members of <see cref="IShape"/> with a dynamic parameter, a classic one and one in an extension block.
/// </summary>
public static class ShapeTagExtensions
{
    public static string Tag(this IShape shape, dynamic tag)
    {
        ArgumentNullException.ThrowIfNull(shape);
        return $"{shape.Name} {(object)tag}";
    }

    extension(IShape shape)
    {
        public string Tagged(dynamic tag) => $"tagged {shape.Name} {(object)tag}";
    }
}
