using System.Collections.Concurrent;
using System.Collections.Immutable;
using System.Reflection;

namespace Doppelganger.Isolation;

/// <summary>
/// Spike API: replaces methods, non-virtual, static and constructors included. A real API would sit behind
/// <c>Mock&lt;T&gt;.Setup</c> and a static setup; this only proves the profiler route.
/// </summary>
public static class Interception
{
    private static readonly ConcurrentDictionary<MethodBase, int> _methodIds = new();
    private static readonly ConcurrentDictionary<int, ImmutableList<Replacement>> _replacements = new();
    private static readonly Lock _rewriteLock = new();

    /// <summary>
    /// Makes calls to <paramref name="method"/> on <paramref name="instance"/> run <paramref name="replacement"/>
    /// instead, until the returned handle is disposed. Calls on other instances run the real method.
    /// </summary>
    /// <param name="instance">The instance whose calls are replaced.</param>
    /// <param name="method">An instance method declared on a class, virtual or not.</param>
    /// <param name="replacement">Gets the call's arguments and returns its result (ignored for <see langword="void"/>).</param>
    /// <returns>A handle that ends the replacement.</returns>
    public static IDisposable Replace(object instance, MethodInfo method, Func<object?[], object?> replacement)
    {
        ArgumentNullException.ThrowIfNull(instance);
        ArgumentNullException.ThrowIfNull(method);
        ArgumentNullException.ThrowIfNull(replacement);

        if (method.IsStatic || method.DeclaringType is not { IsClass: true })
        {
            throw new ArgumentException("Only instance methods of classes have an instance to replace them on.", nameof(method));
        }

        return Add(method, new Replacement(instance, null, (_, arguments) => replacement(arguments)));
    }

    /// <summary>
    /// Makes calls to <paramref name="method"/> run <paramref name="replacement"/> instead, for code running in the
    /// current async flow (this test, and what it awaits or starts), until the returned handle is disposed. Other
    /// tests running in parallel see the real method.
    /// </summary>
    /// <param name="method">A static method or property accessor (<c>DateTime.Now</c>), or a constructor. A replaced
    /// constructor does not run its body: the new object stays uninitialized unless the replacement fills it.</param>
    /// <param name="replacement">Gets the instance (<see langword="null"/> for statics, the new object for
    /// constructors) and the arguments, and returns the result (ignored for <see langword="void"/> and constructors).</param>
    /// <returns>A handle that ends the replacement.</returns>
    public static IDisposable Replace(MethodBase method, Func<object?, object?[], object?> replacement)
    {
        ArgumentNullException.ThrowIfNull(method);
        ArgumentNullException.ThrowIfNull(replacement);

        if (method is ConstructorInfo { IsStatic: false, DeclaringType.IsClass: false })
        {
            throw new ArgumentException("The spike only replaces constructors of classes.", nameof(method));
        }

        // AsyncLocal changes made in a synchronous method stay visible to its caller, and flow into what it awaits
        var scope = new AsyncLocal<bool> { Value = true };
        return Add(method, new Replacement(null, scope, replacement));
    }

    private static Handle Add(MethodBase method, Replacement entry)
    {
        if (method.IsAbstract || method.ContainsGenericParameters)
        {
            throw new ArgumentException("The spike only replaces non-generic methods with a body.", nameof(method));
        }

        var id = GetOrRewrite(method);

        _replacements.AddOrUpdate(id, _ => [entry], (_, list) => list.Add(entry));
        return new Handle(id, entry);
    }

    private static int GetOrRewrite(MethodBase method)
    {
        if (_methodIds.TryGetValue(method, out var id))
        {
            return id;
        }

        lock (_rewriteLock)
        {
            if (!_methodIds.TryGetValue(method, out id))
            {
                id = _methodIds.Count + 1;
                ProfilerBridge.Rewrite(method, id);
                _methodIds[method] = id;
            }

            return id;
        }
    }

    // Called from the prologue the profiler puts in front of every rewritten method, so on every call from any code
    // (for DateTime.Now, the whole process). Kept cheap: one dictionary lookup when nothing is replaced
    internal static bool ShouldIntercept(int id, object? instance) => Find(id, instance) is not null;

    internal static object? Intercept(int id, object? instance, object?[] arguments) =>
        Find(id, instance) is { } replacement
            ? replacement.Invoke(instance, arguments)
            : throw new InvalidOperationException("The replacement was removed while the call was intercepted.");

    private static Replacement? Find(int id, object? instance)
    {
        if (!_replacements.TryGetValue(id, out var list))
        {
            return null;
        }

        // The latest replacement wins
        for (var i = list.Count - 1; i >= 0; i--)
        {
            if (list[i].Matches(instance))
            {
                return list[i];
            }
        }

        return null;
    }

    private sealed record Replacement(object? Instance, AsyncLocal<bool>? Scope, Func<object?, object?[], object?> Invoke)
    {
        public bool Matches(object? instance) => Scope is not null ? Scope.Value : ReferenceEquals(Instance, instance);
    }

    private sealed class Handle(int id, Replacement entry) : IDisposable
    {
        public void Dispose() => _replacements.AddOrUpdate(id, _ => [], (_, list) => list.Remove(entry));
    }
}
