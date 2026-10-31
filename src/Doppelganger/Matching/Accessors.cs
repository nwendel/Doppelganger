using System.Collections.Concurrent;
using System.Reflection;

namespace Doppelganger.Matching;

/// <summary>
/// Maps accessor methods back to the property or event they belong to. Simulacra reports those as plain methods.
/// </summary>
internal static class Accessors
{
    private static readonly ConcurrentDictionary<MethodInfo, PropertyInfo?> _properties = new();
    private static readonly ConcurrentDictionary<MethodInfo, EventInfo?> _events = new();

    public static PropertyInfo? FindProperty(MethodInfo method)
        => method.IsSpecialName
            ? _properties.GetOrAdd(method, static m => m.DeclaringType!.GetProperties().FirstOrDefault(p => IsSameMethod(p.GetMethod, m) || IsSameMethod(p.SetMethod, m)))
            : null;

    public static EventInfo? FindEvent(MethodInfo method)
        => method.IsSpecialName
            ? _events.GetOrAdd(method, static m => m.DeclaringType!.GetEvents().FirstOrDefault(e => IsSameMethod(e.AddMethod, m) || IsSameMethod(e.RemoveMethod, m)))
            : null;

    /// <summary>
    /// Compares methods by handle and declaring type, since the same method can be reflected more than once.
    /// The declaring type matters because instantiations of a generic interface can share a method handle.
    /// </summary>
    public static bool IsSameMethod(MethodInfo? x, MethodInfo? y)
    {
        if (x is null || y is null)
        {
            return x is null && y is null;
        }

        if (x == y)
        {
            return true;
        }

        return x.MethodHandle == y.MethodHandle
            && x.DeclaringType == y.DeclaringType
            && x.GetGenericArguments().AsSpan().SequenceEqual(y.GetGenericArguments());
    }
}
