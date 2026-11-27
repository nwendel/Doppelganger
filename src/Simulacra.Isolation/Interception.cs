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

        return Add(method, new SimulacrumHooks.Replacement(null, new InterceptionScope(), (instance, arguments, _) => replacement(instance, arguments)));
    }

    /// <summary>
    /// Makes calls to the static <paramref name="method"/> run <paramref name="handler"/> where <paramref name="scope"/>
    /// is active, until the returned handle is disposed. The handler can pass a call on to the handler
    /// added before it, or to the real method.
    /// </summary>
    /// <param name="method">A static method or property accessor. The first interception of a method rewrites it.</param>
    /// <param name="scope">
    /// Which code is intercepted: calls made where it is active (see <see cref="InterceptionScope"/>). Create it in a test,
    /// and the code the test runs and awaits is intercepted, while other tests running in parallel call the real method.
    /// </param>
    /// <param name="handler">
    /// Runs instead of the method, with the call's arguments and a <c>next</c> function that passes the call on (with
    /// the same or other arguments) to the handler added before it, or to the real method. Returns the method's result,
    /// boxed, or <see langword="null"/> for a void method.
    /// </param>
    /// <returns>A handle that removes the handler when disposed.</returns>
    /// <exception cref="ArgumentException"><paramref name="method"/> is not static.</exception>
    /// <exception cref="InvalidOperationException">The profiler is not active (see <see cref="Failure"/>), or could not rewrite the method.</exception>
    public static IDisposable Intercept(MethodInfo method, InterceptionScope scope, Func<object?[], Func<object?[], object?>, object?> handler)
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

    /// <summary>
    /// Makes calls to the static <paramref name="method"/> whose first argument <paramref name="firstArgument"/> accepts
    /// run <paramref name="handler"/>, from any code, until the returned handle is disposed; every other call runs the real
    /// method, without calling back into managed code beyond the check. Made for extension methods mocked for one
    /// instance: the check is called on every call of the method in the process, so keep it cheap.
    /// </summary>
    /// <param name="method">
    /// A static method whose first parameter is a reference type, other than a type parameter. A generic method is given
    /// as an instantiation, such as <c>Enumerable.Any&lt;int&gt;</c>; its definition is rewritten once, for all instantiations,
    /// and the real method runs as the instantiation given. A call of another instantiation with an accepted first argument
    /// reaches the handler too, as the profiler can't tell instantiations apart.
    /// </param>
    /// <param name="firstArgument">Whether a call with this first argument, never <see langword="null"/>, is intercepted.</param>
    /// <param name="handler">As for <see cref="Intercept"/>.</param>
    /// <returns>A handle that removes the handler when disposed.</returns>
    /// <exception cref="ArgumentException"><paramref name="method"/> is not static, or its first parameter does not take an object reference as it is.</exception>
    /// <exception cref="InvalidOperationException">The profiler is not active (see <see cref="Failure"/>), or could not rewrite the method.</exception>
    public static IDisposable InterceptFirstArgument(MethodInfo method, Func<object, bool> firstArgument, Func<object?[], Func<object?[], object?>, object?> handler)
    {
        ArgumentNullException.ThrowIfNull(method);
        ArgumentNullException.ThrowIfNull(firstArgument);
        ArgumentNullException.ThrowIfNull(handler);

        if (!SimulacrumHooks.PassesFirstArgument(method) || method.ContainsGenericParameters)
        {
            throw new ArgumentException($"{method.DeclaringType}.{method.Name} is not a static method, without open type parameters, whose first parameter takes an object reference.", nameof(method));
        }

        return Add(
            method.IsGenericMethod ? method.GetGenericMethodDefinition() : method,
            new SimulacrumHooks.Replacement(null, null, (_, arguments, next) => handler(arguments, next)) { Filter = firstArgument, Original = method });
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
