using Doppelganger.Isolation.Target.Shapes;
using Doppelganger.Isolation.Target.Statics;

namespace Doppelganger.Isolation.Target;

/// <summary>
/// Code under test that passes typed arguments to dynamic parameters, so the calls are bound at compile time.
/// </summary>
public class PayloadService(PayloadStore store)
{
    public object? Echo(object value) => store.Echo(value, 1);

    public object? TryGet(int key) => store.TryGet(key, out var value) ? (object)value : null;

    public string Describe(object value) => PayloadStore.Describe(value);

    public string Summarize(object value) => PayloadStore.Summarize(value);

    public string Format(object value) => PayloadFormat.Format(value);

    public string Tag(IShape shape, object tag) => shape.Tag(tag);

    public string Tagged(IShape shape, object tag)
    {
        ArgumentNullException.ThrowIfNull(shape);
        return shape.Tagged(tag);
    }
}
