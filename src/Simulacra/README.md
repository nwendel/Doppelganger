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
