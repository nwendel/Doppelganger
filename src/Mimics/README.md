# Mimics

Source-generated proxies for .NET interfaces. Every mimic is generated at compile time by a Roslyn incremental
generator; nothing is emitted at runtime, so there is no Reflection.Emit or Castle fallback.

## Usage

```csharp
var calculator = Mimic.Create<ICalculator>(new DefaultValueBehavior());

calculator.AddBehavior((invocation, next) =>
    invocation.Method.Name == nameof(ICalculator.Add)
        ? invocation.CreateValueReturn(42)
        : next(invocation));
```

A library built on Mimics exposes its own factory by marking a generic method with `[MimicGenerator]`. The generator
emits a mimic for every set of interfaces the method is called with:

```csharp
public static class Stub
{
    [MimicGenerator]
    public static T Of<T>() where T : class => Mimic.Create<T>(new DefaultValueBehavior());
}

var calculator = Stub.Of<ICalculator>();   // ICalculatorMimic is generated for this call
```

## How it works

- The generator looks for calls to `[MimicGenerator]` methods whose type arguments are concrete interfaces, and emits
  one `internal sealed` class per distinct interface set into `Mimics.Generated`.
- Every interface member is implemented explicitly, so members with the same signature on different interfaces
  never clash. Members with a default implementation keep it.
- Each call becomes an `IMethodInvocation` that runs through the mimic's `BehaviorPipeline`. A behavior either returns
  a result or calls `next`. If no behavior handles a call, it throws `NotImplementedException`.
- `out` arguments carry the caller's current value into the invocation; they are not reset first. A behavior that
  returns without setting them leaves the caller's variable as it was. `DefaultValueBehavior` sets them to default.
- The interface `MethodInfo`s are looked up once per mimic type in static fields. Properties and events are reported
  as their accessor methods, and generic methods are closed over the call's type arguments.
- A module initializer registers each mimic with `Mimic`, so `Mimic.Create` finds it by interface set without
  `Activator` or assembly scanning.

## Not supported (yet)

Reported as `MIMICS001` at the call site: ref returns, ref struct parameters or returns (such as `Span<T>`), pointers,
and static abstract members. Classes cannot be mimicked, only interfaces.

## Layout

| Project | |
|---|---|
| `src/Mimics` | Runtime: `Mimic`, `IMimic`, behaviors, invocation and pipeline. Packs the generator as an analyzer. |
| `src/Mimics.Generator` | The incremental source generator (netstandard2.0). |
| `tests/Mimics.Tests` | End-to-end tests, with the generator wired up as a consumer would get it. |
| `tests/Mimics.Generator.Tests` | Runs the generator through a `GeneratorDriver` and checks output and diagnostics. |
