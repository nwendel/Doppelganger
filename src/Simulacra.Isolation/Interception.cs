using System.Reflection;

namespace Simulacra.Isolation;

/// <summary>
/// Intercepts calls to static methods through the isolation profiler, which attaches itself at startup through the
/// package's startup hook. Doppelganger.Isolation's StaticMock&lt;T&gt; is built on <see cref="Intercept"/>.
/// </summary>
/// <remarks>
/// The internal <c>Replace</c> overloads are the spike's API for constructors and single instances, which are on hold;
/// they stay internal for its tests.
/// </remarks>
public static class Interception
{
    /// <summary>
    /// Gets why the isolation profiler is not active, or <see langword="null"/> when it is and calls can be intercepted.
    /// Check it before intercepting, to report the reason in your own terms: <see cref="Intercept"/> throws with it.
    /// </summary>
    public static string? Failure => ProfilerBridge.Failure;

    /// <summary>
    /// Makes calls to <paramref name="method"/> on <paramref name="instance"/> run <paramref name="replacement"/>
    /// instead, until the returned handle is disposed. Calls on other instances run the real method.
    /// </summary>
    internal static IDisposable Replace(object instance, MethodInfo method, Func<object?[], object?> replacement)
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
    internal static IDisposable Replace(MethodBase method, Func<object?, object?[], object?> replacement)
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
    /// <param name="method">A static method or property accessor. The first interception of a method rewrites it.</param>
    /// <param name="scope">
    /// Which code is intercepted: calls made where its value is <see langword="true"/>. Set it in a test, and the code the
    /// test runs and awaits sees it, while other tests running in parallel call the real method.
    /// </param>
    /// <param name="handler">
    /// Runs instead of the method, with the call's arguments and a <c>next</c> function that passes the call on (with
    /// the same or other arguments) to the handler added before it, or to the real method. Returns the method's result,
    /// boxed, or <see langword="null"/> for a void method.
    /// </param>
    /// <returns>A handle that removes the handler when disposed.</returns>
    /// <exception cref="ArgumentException"><paramref name="method"/> is not static.</exception>
    /// <exception cref="InvalidOperationException">The profiler is not active (see <see cref="Failure"/>), or could not rewrite the method.</exception>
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
