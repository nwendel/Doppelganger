using System.Reflection;

namespace Simulacra.Isolation;

/// <summary>
/// The spike's API for replacing statics and constructors, which are on hold. Kept internal, for its tests, until a
/// static setup API is decided; it shares the profiler hooks with <see cref="SimulacrumHooks"/>.
/// </summary>
internal static class Interception
{
    /// <summary>
    /// Makes calls to <paramref name="method"/> on <paramref name="instance"/> run <paramref name="replacement"/>
    /// instead, until the returned handle is disposed. Calls on other instances run the real method.
    /// </summary>
    public static IDisposable Replace(object instance, MethodInfo method, Func<object?[], object?> replacement)
    {
        ArgumentNullException.ThrowIfNull(instance);
        ArgumentNullException.ThrowIfNull(method);
        ArgumentNullException.ThrowIfNull(replacement);

        if (method.IsStatic || method.DeclaringType is not { IsClass: true })
        {
            throw new ArgumentException("Only instance methods of classes have an instance to replace them on.", nameof(method));
        }

        return Add(method, new SimulacrumHooks.Replacement(instance, null, (_, arguments) => replacement(arguments)));
    }

    /// <summary>
    /// Makes calls to <paramref name="method"/>, a static method or property accessor, or a constructor, run
    /// <paramref name="replacement"/> instead, for code running in the current async flow, until the returned handle is
    /// disposed. A replaced constructor does not run its body.
    /// </summary>
    public static IDisposable Replace(MethodBase method, Func<object?, object?[], object?> replacement)
    {
        ArgumentNullException.ThrowIfNull(method);
        ArgumentNullException.ThrowIfNull(replacement);

        if (method is ConstructorInfo { IsStatic: false, DeclaringType.IsClass: false })
        {
            throw new ArgumentException("Only constructors of classes can be replaced.", nameof(method));
        }

        // AsyncLocal changes made in a synchronous method stay visible to its caller, and flow into what it awaits
        var scope = new AsyncLocal<bool> { Value = true };
        return Add(method, new SimulacrumHooks.Replacement(null, scope, replacement));
    }

    private static Handle Add(MethodBase method, SimulacrumHooks.Replacement replacement)
    {
        var hooked = SimulacrumHooks.GetOrRewrite(method);
        hooked.Add(replacement);
        return new Handle(hooked, replacement);
    }

    private sealed class Handle(SimulacrumHooks.HookedMethod method, SimulacrumHooks.Replacement replacement) : IDisposable
    {
        public void Dispose() => method.Remove(replacement);
    }
}
