# Doppelganger

An opinionated mocking library for .NET interfaces, in the style of classic Moq. Mocks are
[Simulacra](src/Simulacra/README.md): generated at compile time, with nothing emitted at runtime.

There is one way to do each thing. Where Moq has several overloads or styles, Doppelganger keeps one.

## Usage

```csharp
var calculator = Mock.Of<ICalculator>();

calculator.Setup(b => b.Add(1, 2).Returns(3));
calculator.Setup(b => b.Add(It.IsAny<int>(), It.Is<int>(v => v > 10)).Returns((x, y) => x + y));
calculator.Setup(b => b.TryParse(It.IsAny<string>(), It.IsAny<int>())
    .Returns((string text, out int value) => int.TryParse(text, out value)));
calculator.Setup(b => b.Clear().Throws(new InvalidOperationException()));
calculator.Setup(b => b.AddAsync(1, 2).Returns(3));      // async setups take the result
calculator.Setup(b => b.Name.Returns("calc"));
calculator.Setup(b => b.Add(1, 2));                       // does not compile: no Returns

var sut = new Accountant(calculator.Instance);
sut.Work();

calculator.Verify(c => c.Add(1, 2), Times.Once);
calculator.Verify(c => c.Name.Set("total"), Times.Once);
calculator.VerifyNoOtherCalls();
```

## The rules

**Creating**
- `Mock.Of<T>()` creates a loose mock, `Mock.Of<T>(MockBehavior.Strict)` a strict one. It returns a `Mock<T>`, and
  the code under test gets `mock.Instance`. There is no implicit conversion, because C# doesn't allow one to an interface.
- `Mock<T>` only shows mock members: `Setup`, `Verify`, `VerifyNoOtherCalls`, `Raise` and `Instance`. It can't be
  constructed or derived from directly.
- Only interfaces can be mocked, and only directly: there are no recursive mocks. Every mock needs a type known at
  compile time, so create the inner mock and set it up as a return value.

**Setting up**
- `Setup` and `Verify` lambdas get the mock's members, generated for each mocked interface: `b.Add(1, 2)`, `b.Name`,
  `b.Indexer(0)`. Every parameter is an `Arg<T>`, so the compiler checks every argument.
- An argument is a plain value, matched by `Equals`, or a matcher: `It.IsAny<T>()` or `It.Is<T>(predicate)`. Anything
  else (ranges, regexes, sets) is an `It.Is` predicate. Values and matchers mix freely, and a matcher outside a
  setup is a type error, since it is an `Arg<T>`, not a `T`.
- A parameter typed as an interface takes `It.Is(value)` instead of a plain value, because C# doesn't allow implicit
  conversions from interfaces.
- `Setup` takes a lambda that makes one setup and returns it, in the style of FluentRegistration. Only a complete setup
  can be returned, so a member that returns a value without `Returns` or `Throws` is a compile error. A member that
  returns nothing is complete as it is, which allows the call. The lambda must be an inline expression lambda
  (DOPPEL001), so it makes exactly one setup.
- Each setup has exactly one response: `Returns` or `Throws`, or for members that return nothing, optionally `Callback`
  or `Throws`.
- The latest matching setup wins, so a specific setup goes after a general one, and a new setup replaces an old one.
- `Returns` takes a value, or a delegate with exactly the member's parameters that runs on every call, such as
  `(a, b) => a + b`. The delegate type is generated for the member, so its parameter types are inferred and checked.
  `Callback` is only for members that return nothing; for members that return a value, side effects go in `Returns`.
- Async members (`Task`, `Task<T>`, `ValueTask`, `ValueTask<T>`) are set up with the result, never a task.
  `Throws` on an async member returns a faulted task, and so does an exception thrown by a delegate.
- `out` and `ref` parameters take an `Arg<T>` like any other. For `out`, a plain value is the value a matching call
  assigns, and `It.IsAny` leaves it to the delegate, or the default. `ref` arguments are matched like values. The
  delegate has the real `out` and `ref` parameters, and whatever it leaves in them reaches the caller.
- Properties are set up with `b.Name.Returns(...)` and `b.Name.Set(value)`, indexers with `b.Indexer(key).Returns(...)`
  and `b.Indexer(key).Set(value)`.

**Loose and strict**
- Loose mocks return default values for calls without a setup: `null`, zero, or a completed task. Their properties
  remember the values they are set to, and a getter setup takes precedence.
- Strict mocks throw a `MockException` for any call without a setup, including property setters. Allow those with
  `Setup(b => b.Name.Set(It.IsAny<string>()))`.
- Event subscriptions always work, on both.

**Verifying**
- `Verify(c => ..., times)` always takes a `Times`: `Never`, `Once`, `Exactly(n)`, `AtLeast(n)` or `AtMost(n)`.
  There is no `Verifiable()`, `VerifyAll()` or verification of setups; verify the calls you care about.
- Setters are verified with `Verify(c => c.Name.Set("a"), times)`.
- `VerifyNoOtherCalls()` fails if any call was not matched by an earlier `Verify`. Event subscriptions are not counted.
- Failures list every call made on the mock.

**Events**
- `mock.Raise(x => x.Changed += null, args)` calls the subscribed handlers. For `(object sender, ...)` events the
  sender is always the mock, so only the remaining arguments are passed.

## How it works

`Mock.Of<T>()` is a `[SimulacrumGenerator]` method, so the Simulacra generator emits a simulacrum for every interface it is
called with. The simulacrum's pipeline has a single behavior, `MockCore`, which `Mock<T>` creates and keeps next to the
`Instance`. It handles each call in this order:

1. While a setup or verification is recorded, the call is captured and returns a default value.
2. The call is recorded for verification.
3. The latest matching setup responds.
4. Event subscriptions are stored, for `Raise`.
5. Strict mocks throw. Loose mocks remember property values, or return defaults.

The Doppelganger generator finds every `Mock<T>` and `Mock.Of<T>()` and emits the interface's members as C# 14
extension members on `IMockedMembers<T>`, with base interfaces getting their own. A generated member takes an
`Arg<T>` per parameter and returns a setup typed with the member's result and a delegate for its exact signature
(`Func`/`Action`, or a generated delegate when there are `out` or `ref` parameters). Once the lambda has returned, the
setup is recorded by calling the member on the mock with placeholder arguments, which finds the member without
reflection lookups, and the `Arg<T>` matchers are lined up with its parameters.

## Analyzer

`Doppelganger.Analyzers` ships inside the package. The types catch nearly every mistake, so it has one rule:

| Rule | Severity | Reports |
|---|---|---|
| `DOPPEL001` | Error | A `Setup` or `Verify` lambda with a block body, or not written inline, which could make more than one call. |

## Not supported (yet)

Sequences of return values, setting up classes, recursive mocks, mocks that implement more than one interface, and
`params` parameters. Anything Simulacra cannot generate (ref returns, `Span<T>` parameters, static abstract members)
is reported by its generator, and gets no generated member.

## Layout

| Project | |
|---|---|
| `src/Doppelganger` | The library. References Simulacra by project path. Packs the generator and the analyzer. |
| `src/Doppelganger.Generator` | Generates the members of each mocked interface for `Setup` and `Verify` (netstandard2.0). |
| `src/Simulacra`, `src/Simulacra.Generator` | The proxy runtime and its generator. See [its README](src/Simulacra/README.md). |
| `src/Doppelganger.Analyzers` | The Roslyn analyzer for `Setup` and `Verify` lambdas (netstandard2.0). |
| `tests/Doppelganger.Tests` | Tests, with both generators and the analyzer referenced as analyzers. |
| `tests/Doppelganger.Generator.Tests` | Snapshot tests of the generated code, using Verify. Snapshots are in `Snapshots/`. |
| `tests/Doppelganger.Analyzers.Tests` | Runs the generator and analyzer over small compilations, and checks what does not compile. |
| `tests/Simulacra.Tests`, `tests/Simulacra.Generator.Tests` | Simulacra's own tests. |

Simulacra lives in this solution for now, so both are built and tested together. `dotnet pack Doppelganger.slnx` produces
two packages with the same version: `Simulacra` (runtime plus generator) and `Doppelganger` (library plus generator and analyzer), which
depends on `Simulacra`.
