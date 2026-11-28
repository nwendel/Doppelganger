using System.Collections.Concurrent;
using System.Reflection;

namespace Doppelganger.Matching;

// Simulacra reports accessors as plain methods
internal static class Accessors
{
    // Internals too, for classes that grant the test [InternalsVisibleTo]. Static properties are StaticMock<T>'s job.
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

    // Generic reference type arguments may derive from the setup's, like Moq. Value type arguments must match exactly.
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

    // Instantiations of a generic interface can share a method handle, so the declaring type is compared too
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
