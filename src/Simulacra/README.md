# Simulacra

[![CI](https://github.com/nwendel/Doppelganger/actions/workflows/ci.yml/badge.svg?branch=main)](https://github.com/nwendel/Doppelganger/actions/workflows/ci.yml)

Source-generated proxies and interception for .NET, used by [Doppelganger](https://www.nuget.org/packages/Doppelganger). Every simulacrum is generated at compile time; nothing is emitted at runtime.

Calls on a simulacrum run through a pipeline of behaviors:

```csharp
var calculator = Simulacrum.Create<ICalculator>(new AnonymousBehavior((invocation, next) => invocation.CreateValueReturn(42)));
```

With [Simulacra.Isolation](https://www.nuget.org/packages/Simulacra.Isolation), an attribute that is a behavior can intercept any method that carries it, static ones included:

```csharp
[SimulacrumGenerator]
public sealed class MemoizeAttribute : Attribute, ISimulacrumBehavior
{
    public bool AppliesTo(IMethodInvocation invocation) => true;

    public IMethodReturn Execute(IMethodInvocation invocation, ExecuteNext next) => next(invocation);
}

public class Weather
{
    [Memoize]
    public Forecast GetForecast(string city) => ...;
}
```

Without the profiler the method would run without its attributes, so the assembly fails to run instead: its module initializer throws an IsolationException that names the method, its attributes and why the profiler can't intercept, such as the startup hook not running.

The generator reports an attribute that isn't a behavior (SIMULACRA007), a missing Simulacra.Isolation reference (SIMULACRA008) and a method that can't be intercepted (SIMULACRA009). See [Diagnostics](https://github.com/nwendel/Doppelganger/blob/main/docs/diagnostics.md#intercepting-attributes).
