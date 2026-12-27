using System.Reflection;

namespace Simulacra.Isolation;

/// <summary>
/// Intercepts calls of any method with a body, static or not, through the isolation profiler: the first interception of
/// a method rewrites it, and its calls then run the handlers added for it, latest first, until their handles are
/// disposed.
/// </summary>
public static class Interception
{
    private static readonly InterceptionOptions _always = new();

    /// <summary>
    /// Why the profiler can't intercept, or null when it can: it didn't attach, Hot Reload edited code, or the runtime
    /// refused a rewrite. <see cref="Intercept"/> throws an <see cref="IsolationException"/> with it.
    /// </summary>
    public static string? Failure => ProfilerBridge.Failure;

    /// <summary>
    /// Runs <paramref name="handler"/> for calls of <paramref name="method"/>, on any instance, until the returned handle
    /// is disposed. A generic method is given as its definition, and the handler gets the instantiation that was called. A
    /// member of a generic type is given as the member of one instantiation, such as <c>Cache&lt;int&gt;.Get</c>, and only
    /// calls of that instantiation are handled, or as the member of the type's definition, and calls of every
    /// instantiation are.
    /// </summary>
    public static IDisposable Intercept(MethodInfo method, InterceptionHandler handler, InterceptionOptions? options = null)
    {
        ArgumentNullException.ThrowIfNull(method);
        ArgumentNullException.ThrowIfNull(handler);

        options ??= _always;
        if (options.MarkedCallsOnly)
        {
            MarkCalls(method);
        }

        return Add(method, new SimulacrumHooks.Replacement(null, options.IsActive, (instance, called, arguments, next) => handler((MethodInfo)called, instance, arguments, next)) { MarkedCallsOnly = options.MarkedCallsOnly, ObservedCall = options.ObservedCall });
    }

    /// <summary>
    /// Runs <paramref name="handler"/> for calls of the static <paramref name="method"/> whose first argument, an object
    /// reference, passes <paramref name="firstArgument"/>, such as extension methods called on one instance. The check
    /// runs on every call of the method in the process, so keep it cheap. A generic method is given as an instantiation;
    /// its definition is rewritten, and the handler runs for every instantiation called on a first argument that passes.
    /// </summary>
    public static IDisposable InterceptFirstArgument(MethodInfo method, Func<object, bool> firstArgument, InterceptionHandler handler, InterceptionOptions? options = null)
    {
        ArgumentNullException.ThrowIfNull(method);
        ArgumentNullException.ThrowIfNull(firstArgument);
        ArgumentNullException.ThrowIfNull(handler);

        if (!SimulacrumHooks.PassesFirstArgument(method) || method.ContainsGenericParameters)
        {
            throw new ArgumentException($"{method.DeclaringType}.{method.Name} is not a static method, without open type parameters, whose first parameter takes an object reference.", nameof(method));
        }

        options ??= _always;
        if (options.MarkedCallsOnly)
        {
            MarkCalls(method);
        }

        return Add(
            method.IsGenericMethod ? method.GetGenericMethodDefinition() : method,
            new SimulacrumHooks.Replacement(null, options.IsActive, (instance, called, arguments, next) => handler((MethodInfo)called, instance, arguments, next)) { Filter = firstArgument, MarkedCallsOnly = options.MarkedCallsOnly, ObservedCall = options.ObservedCall });
    }

    /// <summary>
    /// The statics of <paramref name="type"/>, accessors included, that marked or observed code calls or takes the
    /// address of. A generic method is given as its definition. For an instantiation of a generic type, the statics that
    /// code calls on any instantiation.
    /// </summary>
    public static IEnumerable<MethodInfo> CalledStaticsOf(Type type)
    {
        ArgumentNullException.ThrowIfNull(type);
        return MarkedCode.CalledStaticsOf(type);
    }

    /// <summary>
    /// Whether marked or observed code calls <paramref name="method"/>, or takes its address. A generic method's
    /// instantiations all count.
    /// </summary>
    public static bool IsCalledFromMarkedCode(MethodInfo method)
    {
        ArgumentNullException.ThrowIfNull(method);
        return MarkedCode.Calls(method.IsGenericMethod ? method.GetGenericMethodDefinition() : method);
    }

    /// <summary>
    /// Rewrites <paramref name="method"/> and marks its calls in marked and observed code, ahead of any handler; nothing
    /// when neither calls it. Only code that hasn't started running can be marked, so call it from a module initializer.
    /// A generic method is marked for all its instantiations.
    /// </summary>
    public static void MarkCalls(MethodInfo method)
    {
        if (IsCalledFromMarkedCode(method))
        {
            MarkedCode.MarkCallers(SimulacrumHooks.GetOrRewrite(method.IsGenericMethod ? method.GetGenericMethodDefinition() : method));
        }
    }

    /// <summary>
    /// The next call of <paramref name="method"/> on this thread counts as made from marked code: for calls made by
    /// reflection, which the profiler can't mark.
    /// </summary>
    public static void MarkNextCall(MethodInfo method)
    {
        ArgumentNullException.ThrowIfNull(method);
        SimulacrumHooks.MarkCall(SimulacrumHooks.GetOrRewrite(method.IsGenericMethod ? method.GetGenericMethodDefinition() : method).Id);
    }

    /// <summary>
    /// The method <paramref name="delegate"/> calls. Marked code creates delegates of rewritten methods from wrappers,
    /// which stand for the method they wrap.
    /// </summary>
    public static MethodInfo GetMethod(Delegate @delegate)
    {
        ArgumentNullException.ThrowIfNull(@delegate);
        return MarkedCode.Unwrap(@delegate.Method);
    }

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

        // Set in this synchronous method, so it stays visible to the caller and flows into what it awaits
        var flow = new AsyncLocal<bool> { Value = true };
        return Add(method, new SimulacrumHooks.Replacement(null, () => flow.Value, (instance, _, arguments, _) => replacement(instance, arguments)));
    }

    // All instantiations of a generic type share the rewritten method
    private static Handle Add(MethodBase method, SimulacrumHooks.Replacement replacement)
    {
        var hooked = SimulacrumHooks.GetOrRewrite(method);
        if (method.DeclaringType is { IsConstructedGenericType: true } instantiation)
        {
            replacement = replacement with { DeclaringType = instantiation };
        }

        // A rewrite the runtime refused leaves the calls running the real code, unnoticed
        if (Failure is { } failure)
        {
            throw new IsolationException(failure);
        }

        hooked.Add(replacement);
        return new Handle(hooked, replacement);
    }

    private sealed class Handle(SimulacrumHooks.HookedMethod method, SimulacrumHooks.Replacement replacement) : IDisposable
    {
        public void Dispose() => method.Remove(replacement);
    }
}
