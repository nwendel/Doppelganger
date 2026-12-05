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
    // instantiation that was called; a non-generic one is given itself. ownCodeOnly limits it to calls made from the
    // user's own code (see OwnCode).
    public static IDisposable Intercept(MethodInfo method, InterceptionScope scope, Func<MethodInfo, object?[], Func<object?[], object?>, object?> handler, bool ownCodeOnly = false)
    {
        ArgumentNullException.ThrowIfNull(method);
        ArgumentNullException.ThrowIfNull(scope);
        ArgumentNullException.ThrowIfNull(handler);

        if (!method.IsStatic)
        {
            throw new ArgumentException($"{method.DeclaringType}.{method.Name} is not static.", nameof(method));
        }

        if (ownCodeOnly)
        {
            PrepareOwnCalls(method);
        }

        return Add(method, new SimulacrumHooks.Replacement(null, scope, (_, called, arguments, next) => handler((MethodInfo)called, arguments, next)) { OwnCodeOnly = ownCodeOnly });
    }

    // For extension methods mocked for one instance: calls whose first argument passes the check run the handler, from
    // any code. The check runs on every call of the method in the process, so keep it cheap. A generic method is given
    // as an instantiation; its definition is rewritten for all of them, and the handler runs for every instantiation
    // called on a receiver that passes the check.
    public static IDisposable InterceptFirstArgument(MethodInfo method, Func<object, bool> firstArgument, Func<object?[], Func<object?[], object?>, object?> handler, bool ownCodeOnly = false)
    {
        ArgumentNullException.ThrowIfNull(method);
        ArgumentNullException.ThrowIfNull(firstArgument);
        ArgumentNullException.ThrowIfNull(handler);

        if (!SimulacrumHooks.PassesFirstArgument(method) || method.ContainsGenericParameters)
        {
            throw new ArgumentException($"{method.DeclaringType}.{method.Name} is not a static method, without open type parameters, whose first parameter takes an object reference.", nameof(method));
        }

        if (ownCodeOnly)
        {
            PrepareOwnCalls(method);
        }

        return Add(
            method.IsGenericMethod ? method.GetGenericMethodDefinition() : method,
            new SimulacrumHooks.Replacement(null, null, (_, _, arguments, next) => handler(arguments, next)) { Filter = firstArgument, OwnCodeOnly = ownCodeOnly });
    }

    // The statics of type, accessors included, that the user's own code calls or takes the address of
    public static IEnumerable<MethodInfo> CalledStaticsOf(Type type)
    {
        ArgumentNullException.ThrowIfNull(type);
        return OwnCode.CalledStaticsOf(type);
    }

    // The method a delegate calls. The user's own code creates delegates of hooked methods from wrappers (see OwnCode),
    // which stand for the method they wrap.
    public static MethodInfo GetMethod(Delegate @delegate)
    {
        ArgumentNullException.ThrowIfNull(@delegate);
        return OwnCode.Unwrap(@delegate.Method);
    }

    // Whether the user's own code calls method, or takes its address. A generic method's instantiations all count.
    public static bool IsCalledByOwnCode(MethodInfo method)
    {
        ArgumentNullException.ThrowIfNull(method);
        return OwnCode.Calls(method.IsGenericMethod ? method.GetGenericMethodDefinition() : method);
    }

    // Rewrites method and marks its calls in the user's own code (see OwnCode), ahead of any handler; nothing when the
    // user's code never calls it. Only code that hasn't started running yet can be marked, so this is called from module
    // initializers, before any test runs. A generic method is marked for all its instantiations.
    public static void PrepareOwnCalls(MethodInfo method)
    {
        if (IsCalledByOwnCode(method))
        {
            OwnCode.MarkCallers(SimulacrumHooks.GetOrRewrite(method.IsGenericMethod ? method.GetGenericMethodDefinition() : method));
        }
    }

    // The next call of method on this thread counts as made from the user's own code: for calls a mock makes by
    // reflection on the user's behalf, which the profiler can't mark
    public static void MarkNextCallAsOwn(MethodInfo method)
    {
        ArgumentNullException.ThrowIfNull(method);
        SimulacrumHooks.MarkOwnCall(SimulacrumHooks.GetOrRewrite(method.IsGenericMethod ? method.GetGenericMethodDefinition() : method).Id);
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
