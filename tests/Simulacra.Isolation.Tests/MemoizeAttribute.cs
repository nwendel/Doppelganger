using System.Collections.Concurrent;

namespace Simulacra.Isolation.Tests;

// What a memoization library built on Simulacra looks like: an attribute that is the behavior
[SimulacrumGenerator]
[AttributeUsage(AttributeTargets.Method)]
public sealed class MemoizeAttribute : Attribute, ISimulacrumBehavior
{
    private readonly ConcurrentDictionary<(object? Instance, string Arguments), IMethodReturn> _results = new();

    public bool AppliesTo(IMethodInvocation invocation) => true;

    public IMethodReturn Execute(IMethodInvocation invocation, ExecuteNext next)
    {
        ArgumentNullException.ThrowIfNull(invocation);
        ArgumentNullException.ThrowIfNull(next);

        var key = (invocation.Instance, $"{invocation.Method.DeclaringType}.{invocation.Method}({string.Join(", ", invocation.Arguments)})");
        return _results.GetOrAdd(key, _ => next(invocation));
    }
}
