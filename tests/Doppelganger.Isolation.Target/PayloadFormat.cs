namespace Doppelganger.Isolation.Target;

/// <summary>
/// A static class with a dynamic parameter.
/// </summary>
public static class PayloadFormat
{
    public static string Format(dynamic value) => throw new InvalidOperationException($"Can't format {(object)value}");
}
