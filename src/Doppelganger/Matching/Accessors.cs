using System.Collections.Concurrent;
using System.Reflection;

namespace Doppelganger.Matching;

/// <summary>
/// Maps accessor methods back to the property or event they belong to. Simulacra reports those as plain methods.
/// </summary>
internal static class Accessors
{
    // Internal members of a class are mocked too, when the class's assembly grants the test [InternalsVisibleTo]. Static
    // properties are mocked by StaticMock<T>
    private const BindingFlags _declared = BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance | BindingFlags.Static | BindingFlags.DeclaredOnly;

    private static readonly ConcurrentDictionary<MethodInfo, PropertyInfo?> _properties = new();
    private static readonly ConcurrentDictionary<MethodInfo, EventInfo?> _events = new();

    public static PropertyInfo? FindProperty(MethodInfo method)
        => method.IsSpecialName
            ? _properties.GetOrAdd(method, static m => m.DeclaringType!.GetProperties(_declared).FirstOrDefault(p => IsSameMethod(p.GetMethod, m) || IsSameMethod(p.SetMethod, m)))
            : null;

    public static EventInfo? FindEvent(MethodInfo method)
        => method.IsSpecialName
            ? _events.GetOrAdd(method, static m => m.DeclaringType!.GetEvents(_declared).FirstOrDefault(e => IsSameMethod(e.AddMethod, m) || IsSameMethod(e.RemoveMethod, m)))
            : null;

    /// <summary>
    /// Whether a setup of <paramref name="setup"/> applies to a call of <paramref name="call"/>: the same method, or the
    /// same generic method with reference type arguments that derive from the setup's, as Moq matches them. Value type
    /// arguments must be the same.
    /// </summary>
    public static bool IsSameOrDerivedMethod(MethodInfo setup, MethodInfo call)
    {
        if (IsSameMethod(setup, call))
        {
            return true;
        }

        if (!setup.IsGenericMethod || !call.IsGenericMethod || setup.DeclaringType != call.DeclaringType
            || setup.GetGenericMethodDefinition().MethodHandle != call.GetGenericMethodDefinition().MethodHandle)
        {
            return false;
        }

        var setupArguments = setup.GetGenericArguments();
        var callArguments = call.GetGenericArguments();
        for (var i = 0; i < setupArguments.Length; i++)
        {
            if (setupArguments[i] != callArguments[i] && (callArguments[i].IsValueType || !setupArguments[i].IsAssignableFrom(callArguments[i])))
            {
                return false;
            }
        }

        return true;
    }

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
