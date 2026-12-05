namespace Doppelganger.Isolation.Target;

/// <summary>An extension method on <see cref="object"/>, like an assertion library's <c>Should()</c>.</summary>
public static class ObjectExtensions
{
    public static string Inspect(this object value) => $"real {value?.GetType().Name}";
}
