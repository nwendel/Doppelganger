using System.Reflection;

namespace Simulacra.Isolation;

// Intercepts calls to static methods through the isolation profiler. Doppelganger.Isolation's static and extension
// mocks are built on Intercept and InterceptFirstArgument; the Replace overloads are only used by tests.
internal static class Interception
{
    // Why the profiler isn't active, or null when it is. Intercept throws with it
    public static string? Failure => ProfilerBridge.Failure;

    // Only for this instance; other instances run the real method
    internal static IDisposable Replace(object instance, MethodInfo method, Func<object?[], object?> replacement)
    {
        ArgumentNullException.ThrowIfNull(instance);
        ArgumentNullException.ThrowIfNull(method);
        ArgumentNullException.ThrowIfNull(replacement);

        if (method.IsStatic || method.DeclaringType is not { IsClass: true })
        {
            throw new ArgumentException("Only instance methods of classes have an instance to replace them on.", nameof(method));
        }

        return Add(method, new SimulacrumHooks.Replacement(instance, null, (_, _, arguments, _) => replacement(arguments)));
    }

    // Static methods, accessors or constructors, for the current async flow. A replaced constructor doesn't run its
    // body.
    internal static IDisposable Replace(MethodBase method, Func<object?, object?[], object?> replacement)
    {
        ArgumentNullException.ThrowIfNull(method);
        ArgumentNullException.ThrowIfNull(replacement);

        if (method is ConstructorInfo { IsStatic: false, DeclaringType.IsClass: false })
        {
            throw new ArgumentException("Only constructors of classes can be replaced.", nameof(method));
        }

        return Add(method, new SimulacrumHooks.Replacement(null, new InterceptionScope(), (instance, _, arguments, _) => replacement(instance, arguments)));
    }

    // Calls made where the scope is active run the handler until the handle is disposed. next passes a call on to the
    // handler added before, or to the real method. The first interception of a method rewrites it. By-reference
    // arguments are given as the values they point to; what the handler leaves in their place in the array it was given
    // is assigned to the ref and out ones. A generic method is given as its definition, and the handler is given the
    // instantiation that was called; a non-generic one is given itself.
    public static IDisposable Intercept(MethodInfo method, InterceptionScope scope, Func<MethodInfo, object?[], Func<object?[], object?>, object?> handler)
    {
        ArgumentNullException.ThrowIfNull(method);
        ArgumentNullException.ThrowIfNull(scope);
        ArgumentNullException.ThrowIfNull(handler);

        if (!method.IsStatic)
        {
            throw new ArgumentException($"{method.DeclaringType}.{method.Name} is not static.", nameof(method));
        }

        return Add(method, new SimulacrumHooks.Replacement(null, scope, (_, called, arguments, next) => handler((MethodInfo)called, arguments, next)));
    }

    // For extension methods mocked for one instance: calls whose first argument passes the check run the handler, from
    // any code. The check runs on every call of the method in the process, so keep it cheap. A generic method is given
    // as an instantiation; its definition is rewritten for all of them, and the handler runs for every instantiation
    // called on a receiver that passes the check.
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
            new SimulacrumHooks.Replacement(null, null, (_, _, arguments, next) => handler(arguments, next)) { Filter = firstArgument });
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
