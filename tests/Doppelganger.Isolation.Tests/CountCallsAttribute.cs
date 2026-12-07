using System.Collections.Concurrent;
using Simulacra;

namespace Doppelganger.Isolation.Tests;

[SimulacrumGenerator]
[AttributeUsage(AttributeTargets.Method)]
public sealed class CountCallsAttribute : Attribute, ISimulacrumBehavior
{
    private static readonly ConcurrentDictionary<string, int> _calls = new();

    public static int Of(string method) => _calls.GetValueOrDefault(method);

    public bool AppliesTo(IMethodInvocation invocation) => true;

    public IMethodReturn Execute(IMethodInvocation invocation, ExecuteNext next)
    {
        ArgumentNullException.ThrowIfNull(invocation);
        ArgumentNullException.ThrowIfNull(next);

        _calls.AddOrUpdate(invocation.Method.Name, 1, static (_, count) => count + 1);
        return next(invocation);
    }
}
