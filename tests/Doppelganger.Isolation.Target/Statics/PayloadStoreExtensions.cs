namespace Doppelganger.Isolation.Target.Statics;

/// <summary>
/// A static extension member with a dynamic parameter.
/// </summary>
public static class PayloadStoreExtensions
{
    extension(PayloadStore)
    {
        public static string Summarize(dynamic value) => throw new InvalidOperationException($"Can't summarize {(object)value}");
    }
}
