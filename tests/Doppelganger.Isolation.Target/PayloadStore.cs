namespace Doppelganger.Isolation.Target;

/// <summary>
/// Members with dynamic parameters: non-virtual, static, and static extension members in
/// <see cref="Statics.PayloadStoreExtensions"/>. The real ones fail, so a test sees whether its mock answered.
/// </summary>
public class PayloadStore
{
    public dynamic Echo(dynamic value, int marker) => throw new InvalidOperationException($"Can't echo {(object)value} ({marker})");

    public bool TryGet(int key, out dynamic value) => throw new InvalidOperationException($"No payload {key}");

    public static string Describe(dynamic value) => throw new InvalidOperationException($"Can't describe {(object)value}");
}
