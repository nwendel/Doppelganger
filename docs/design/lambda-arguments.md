# Matching lambda arguments by what they call (design notes)

Status: **discussion only, nothing built or tested.** Written 2026-11-10 to pick up later.
Naming and syntax follow the current code: `new Mock<T>()`, `.Instance`, `IMockedMembers<T>`, `Slot`,
`using static Doppelganger.Arguments;`.

## The problem

Code under test often passes a lambda to a dependency:

```csharp
public void Run(string value)
{
    _something.Asdf(x => x.CallIt(value));
}
```

A test wants to set up or verify `Asdf` based on **what the lambda does**: it calls `CallIt` with `value`. Today a
delegate argument is matched like any other value, by equality. A lambda written in the code under test never equals
one written in the test, so the only option is a predicate that runs the delegate itself:

```csharp
something.Setup(b => b.Asdf(Any<Action<IFoo>>(a => CallsIt(a, "hello"))));

static bool CallsIt(Action<IFoo> action, string expected)
{
    string? seen = null;
    var foo = new Mock<IFoo>();
    foo.Setup(b => b.CallIt(Any<string>()).Callback(v => seen = v));
    action(foo.Instance);
    return seen == expected;
}
```

Or capture the delegate with `Callback`, run it against a second mock after the act, and `Verify` that mock. Both
work, but both are verbose, and a failed predicate only says "didn't match".

## Proposal: an inline lambda means "a lambda that makes this call"

Write the same lambda as the code under test, in `Setup` and `Verify`:

```csharp
something.Setup(b => b.Asdf(x => x.CallIt("hello")));
something.Setup(b => b.Asdf(x => x.CallIt(Any<string>())));
something.Verify(c => c.Asdf(x => x.CallIt("hello")), t => t.Once);
```

`Asdf` matches when the delegate it receives, run against a throwaway mock of `IFoo`, calls `CallIt("hello")`.
Arguments of the inner call are plain values or matchers, as everywhere else.

### Why no new API name is needed

The generated members already take the real parameter types (`Asdf(Action<IFoo> action)`), so this syntax compiles
today. It just never matches, because two separately written lambdas are never equal. Since the form is useless now,
it can get the new meaning without breaking anything.

### Three ways to match a delegate argument, all existing syntax

| Test writes | Matches |
|---|---|
| `b.Asdf(x => x.CallIt(value))` (inline lambda) | any delegate that makes that call |
| `b.Asdf(handler)`, `b.Asdf(Handlers.Handle)` (variable, method group) | that exact delegate, by equality as today |
| `b.Asdf(Any<Action<IFoo>>(a => ...))` | anything the predicate accepts (escape hatch) |

Delegates are equal when they have the same method and target, so the second row covers a delegate the test handed
to the code under test, and static method groups. Matching an inline lambda in the code under test by identity
(`a.Method`, closure fields through reflection) stays unsupported: compiler-generated names like `<Run>b__3_0` break on
any refactor.

## How it would work

1. **Generator.** The interceptor already rewrites each `Setup`/`Verify` call site and decides per argument whether
   it's a value or a matcher (`Slot.Value`, matcher slots). An inline lambda for a delegate-typed parameter becomes a
   third kind of slot that holds the expected inner call. The generator records it the same way it records a normal
   setup call, so `Any`/`Not` inside it get their own slots and positions.
2. **Matching.** For an actual call, the runtime creates a loose recording mock of the lambda's parameter type, runs
   the received delegate against it, and checks whether any recorded call matches the expected inner call with the
   existing `CallMatcher`. Extra calls the lambda makes are allowed.
3. **Verify.** No extra work: the call log keeps the delegate, so it is replayed when the check runs.
4. **Failure messages.** Describe what the lambda actually did, for example
   `Expected ISomething.Asdf(x => x.CallIt("hello")) ... Calls made: ISomething.Asdf(x => x.CallIt("b"))`.

## Open decisions

- **Side effects.** Matching runs the code under test's lambda. Run each delegate at most once and cache the calls it
  made (for example a `ConditionalWeakTable` keyed by the delegate), so several setups and verifies don't rerun it.
- **Supported shapes, first version.** Expression lambdas making one call on their single parameter:
  `Action<IFoo>`, `Func<IFoo, T>` (the recording mock returns defaults), `async x => await x.SaveAsync(v)` (loose
  mocks return completed tasks, so the delegate runs to completion synchronously).
- **Later.** Block bodies (`x => { x.A(); x.B(1); }` meaning "makes all of these", in order or not), several
  parameters (`(x, y) => x.CallIt(y)`: which get mocks, which get defaults), chained calls (`x => x.Get().CallIt(v)`).
- **`Expression<Func<IFoo, T>>` parameters.** Same syntax; the runtime compiles the received expression and runs it.
  Expression trees have no value equality, so this is the only practical way to match them.
- **Mock class for the parameter type.** The recording mock of `IFoo` needs a simulacrum even when no
  `new Mock<IFoo>()` appears in the code. Simulacra can't find it: it only sees calls to `[SimulacrumGenerator]`
  methods with concrete type arguments, generators don't see each other's output, and inside a Setup lambda
  `b.Asdf(...)` doesn't bind for Simulacra (it's a generated member), so it can't even tell that `x` is an `IFoo`.
  Generating simulacra stays Simulacra's job only.
  **Preferred: speculative binding against the stand-in's type.** A generic Simulacra marker says "an expression of
  this type stands for a `T`", for example on `IMockedMembers<T>`'s type parameter (name open:
  `[SimulacrumStandIn]`). For an invocation that doesn't bind, on a receiver of a marked type, with an inline lambda
  argument, Simulacra rebinds it speculatively (`SemanticModel.GetSpeculativeSymbolInfo`) with the receiver replaced
  by an expression of type `T`. The generated members mirror `T`'s parameters exactly, so Roslyn's own overload
  resolution picks the same overload and types the lambda: `x` is `IFoo`. Simulacra generates a simulacrum for
  exactly the types used this way, and nested lambdas (`x => x.CallIt(y => ...)`) bind normally from there, since
  `x` is a real `IFoo`. A type that can't be simulated gets a Simulacra diagnostic on the lambda itself.
  Generic: nothing in it is about mocking, only "this type stands for that one". Open: members with no counterpart
  on `T` (`.Set`, indexers, `New`) are skipped; check that speculative binding sees matchers like `Any<T>()` fine
  (they're ordinary generic methods, so it should).
  Fallback, less precise: an opt-in on the attribute, `[SimulacrumGenerator(LambdaParameters = true)]`, on `Mock<T>`'s
  constructors. When Simulacra generates a simulacrum for `ISomething`, it also generates one for every mockable
  type that a delegate-typed parameter of its members passes in: `Asdf(Action<IFoo>)`, `Func<IFoo, T>` and
  `Expression<Func<IFoo, T>>` all give `IFoo`. It only reads `ISomething`'s member signatures, which it already
  walks, so it needs nothing from Doppelganger and no look inside Setup lambdas. Transitive with a cycle guard
  (for `x => x.CallIt(y => ...)`), or one level to start.
  Cost: simulacra for types no test uses as a lambda; usually few, and only for mocked types. Types that can't be
  mocked are skipped silently, since they may never be used; Doppelganger's analyzer reports an inline lambda whose
  parameter type has no simulacrum, at the Setup or Verify where it is written (a diagnostic only, no generation).
  Rejected: the Doppelganger generator emitting simulacra (generation must stay in Simulacra); a runtime
  `DispatchProxy` (interfaces only, Reflection.Emit); teaching Simulacra to look inside Setup lambdas (it would
  have to redo Doppelganger's member resolution, since generated members don't bind for it).
- **Analyzer.** DOPPEL002 must accept matchers inside an inline lambda argument, and still flag them anywhere else.
- **Strict mocks.** The throwaway recording mock is always loose, whatever the outer mock's behavior.

## Other frameworks

- **Moq, FakeItEasy:** no special support; `It.Is<Action<T>>(...)` / `A<Action<T>>.That.Matches(...)`, or capture
  the delegate in a callback and run it.
- **NSubstitute:** `Arg.Invoke(...)` / `Arg.InvokeDelegate<T>(...)` call a delegate argument with given values, but
  don't match on what it does.

Doppelganger would be the first to match on a lambda's behavior with the same syntax the code under test uses.
