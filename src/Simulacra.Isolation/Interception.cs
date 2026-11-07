using System.Reflection;

namespace Simulacra.Isolation;

/// <summary>
/// Replaces statics and constructors through the profiler hooks it shares with <see cref="SimulacrumHooks"/>.
/// Doppelganger.Isolation's StaticMock&lt;T&gt; uses <see cref="Intercept"/>; the rest is the spike's API for constructors,
/// which are on hold, kept internal for its tests.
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

        return Add(method, new SimulacrumHooks.Replacement(instance, null, (_, arguments, _) => replacement(arguments)));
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
        return Add(method, new SimulacrumHooks.Replacement(null, scope, (instance, arguments, _) => replacement(instance, arguments)));
    }

    /// <summary>
    /// Makes calls to the static <paramref name="method"/> run <paramref name="handler"/> while <paramref name="scope"/>
    /// is true in the calling flow, until the returned handle is disposed. The handler can pass a call on to the handler
    /// added before it, or to the real method.
    /// </summary>
    public static IDisposable Intercept(MethodInfo method, AsyncLocal<bool> scope, Func<object?[], Func<object?[], object?>, object?> handler)
    {
        ArgumentNullException.ThrowIfNull(method);
        ArgumentNullException.ThrowIfNull(scope);
        ArgumentNullException.ThrowIfNull(handler);

        if (!method.IsStatic)
        {
            throw new ArgumentException($"{method.DeclaringType}.{method.Name} is not static.", nameof(method));
        }

        return Add(method, new SimulacrumHooks.Replacement(null, scope, (_, arguments, next) => handler(arguments, next)));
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
