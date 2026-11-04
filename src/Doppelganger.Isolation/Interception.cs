using System.Collections.Concurrent;
using System.Collections.Immutable;
using System.Reflection;

namespace Doppelganger.Isolation;

/// <summary>
/// Spike API: replaces a method for one instance, non-virtual methods included. A real API would sit behind
/// <c>Mock&lt;T&gt;.Setup</c>; this only proves the profiler route.
/// </summary>
public static class Interception
{
    private static readonly ConcurrentDictionary<MethodInfo, int> _methodIds = new();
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

        if (method.IsStatic || method.IsAbstract || method.DeclaringType is not { IsClass: true } || method.ContainsGenericParameters)
        {
            throw new ArgumentException("The spike only replaces non-generic, non-abstract instance methods of classes.", nameof(method));
        }

        var id = GetOrRewrite(method);
        var entry = new Replacement(instance, replacement);

        _replacements.AddOrUpdate(id, _ => [entry], (_, list) => list.Add(entry));
        return new Handle(id, entry);
    }

    private static int GetOrRewrite(MethodInfo method)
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

    // Called from the prologue the profiler puts in front of every rewritten method. Kept cheap: a real call on an
    // instance without replacements costs one dictionary lookup
    internal static bool ShouldIntercept(int id, object? instance) => Find(id, instance) is not null;

    internal static object? Intercept(int id, object? instance, object?[] arguments) =>
        Find(id, instance) is { } replacement
            ? replacement.Invoke(arguments)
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
            if (ReferenceEquals(list[i].Instance, instance))
            {
                return list[i];
            }
        }

        return null;
    }

    private sealed record Replacement(object Instance, Func<object?[], object?> Invoke);

    private sealed class Handle(int id, Replacement entry) : IDisposable
    {
        public void Dispose() => _replacements.AddOrUpdate(id, _ => [], (_, list) => list.Remove(entry));
    }
}
