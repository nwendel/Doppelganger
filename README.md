# Doppelganger

An opinionated mocking library for .NET interfaces, in the style of classic Moq. Mocks are
[Simulacra](src/Simulacra/README.md): generated at compile time, with nothing emitted at runtime.

There is one way to do each thing. Where Moq has several overloads or styles, Doppelganger keeps one.

## Usage

```csharp
using static Doppelganger.Arguments;

var calculator = new Mock<ICalculator>();

calculator.Setup(b => b.Add(1, 2).Returns(3));
calculator.Setup(b => b.Add(Any<int>(), Any<int>(v => v > 10)).ReturnsUsing((x, y) => x + y));
calculator.Setup(b => b.TryParse(Any<string>(), out _)
    .ReturnsUsing((string text, out int value) => int.TryParse(text, out value)));
calculator.Setup(b => b.TryParse("1", out Out(1)).Returns(true));
calculator.Setup(b => b.Clear().Throws(new InvalidOperationException()));
calculator.Setup(b => b.AddAsync(1, 2).Returns(3));      // async setups take the result
calculator.Setup(b => b.Name.Returns(null));
calculator.Setup(b => b.Add(1, 2));                       // does not compile: no Returns

var sut = new Accountant(calculator.Instance);
sut.Work();

calculator.Verify(c => c.Add(1, 2), Times.Once);
calculator.Verify(c => c.Name.Set("total"), Times.Once);
calculator.VerifyNoOtherCalls();
```

## The rules

**Creating**
- `new Mock<T>()` creates a loose mock, `new Mock<T>(MockBehavior.Strict)` a strict one; target-typed `new()` works too,
  as in `private readonly Mock<IService> _service = new();`. The code under test gets `mock.Instance`. There is no implicit conversion, because C# doesn't allow one to an interface.
- `Mock<T>` only shows mock members: `Setup`, `Verify`, `VerifyNoOtherCalls`, `Raise` and `Instance`. It can't be
  derived from.
- Interfaces and delegate types can be mocked, and only directly: there are no recursive mocks. Every mock needs a type
  known at compile time, so create the inner mock and set it up as a return value.
- Anything else, such as `new Mock<SomeClass>()`, is a compile error at the creation: `SIMULACRA003` from the
  Simulacra generator, which sees every `new Mock<T>()` because the constructor is marked `[SimulacrumGenerator]`.
  Structs, enums and static classes don't compile already, because `Mock<T>` requires a class type.
- A generic helper that creates a `new Mock<T>()` with its own type parameter must be marked `[SimulacrumGenerator]`
  (from Simulacra), so the mocks of its callers are generated and checked: `[SimulacrumGenerator] static Mock<T>
  MockOf<T>() where T : class => new();`. A generic type that does so must have all its constructors marked. Otherwise
  `SIMULACRA004` is reported at the creation. A marked helper
  that returns a `Mock<T>` also gets the setup members for the types its callers pass.
- A mocked delegate's `Instance` is a delegate of that type, to pass wherever one is expected. It is set up and verified
  through its `Invoke` method: `resolver.Setup(x => x.Invoke(ArtifactType.Pdf).Returns(pdf))`,
  `resolver.Verify(x => x.Invoke(Any<ArtifactType>()), Times.Once)`. `x => x(...)` does not work, because the
  lambda gets the mock's members, not a delegate, and C# has no way to make those invocable.

**Setting up**
- `Setup` and `Verify` lambdas get the mock's members, generated for each mocked interface with exactly the interface's
  signatures: `b.Add(1, 2)`, `b.Name`, `b.Indexer(0)`. One setup member per interface member, so overload resolution,
  type inference, optional and `params` arguments, user-defined conversions (`"key"` for a `RedisKey`) and nullable
  annotations work as in a call on the interface.
- An argument is a plain value, matched by `Equals` (collections by their elements), or a matcher from
  `Arguments`, imported with `using static Doppelganger.Arguments;`: `Any<T>()`, `Any<T>(predicate)`, `Is(value)` or
  `Not(value)`. Anything else (ranges, regexes, sets) is an `Any` predicate. Values and
  matchers mix freely. A matcher of a derived type only matches arguments of that type:
  `b.Execute(Any<SaveCommand>(c => c.Name == "a"))` for `Execute(Command command)`.
- A matcher returns a placeholder, `default`. The generator intercepts every setup member call in a `Setup` or `Verify`
  lambda and tells the runtime which arguments are written as matchers, so `b.Add(0, Any<int>())` matches calls
  with a first argument of 0, just as it reads. Write matchers directly as arguments (or inside `Ref` for `ref`): a
  matcher in a local, a helper or another expression makes the setup throw, and the analyzer warns (DOPPEL002). The
  package turns on interceptors for the `Doppelganger.Interceptors` namespace (`InterceptorsNamespaces`); a project that
  references Doppelganger by project path imports `buildTransitive/Doppelganger.targets` itself. Setups of members of a
  generic base interface mocked with type parameters, in generic code, are not intercepted, and pair matchers by their
  placeholder values instead: there a plain argument equal to `default` next to a matcher of its type needs `Is`.
- Optional parameters can be left out like in a call, and then match their default value.
- A `params` parameter takes its elements like a call: `b.Authenticate("a", Any<string>())` matches calls with
  exactly those two elements, `b.Authenticate()` an empty call, and a single array, `Any<string[]>()` or `null`
  the whole collection.
- `out` parameters are passed with `out`, as in a call: `out _` or `out var value` leave the value to the delegate, or
  the default, and `out Out(42)` assigns 42. `ref` parameters are passed with `ref`: `ref local` matches the
  local's current value, `ref Ref(5)` matches 5, and `ref Ref(Any<int>())` anything. `in` parameters take
  plain values and matchers like any other; `in Ref(...)` picks an `in` overload. The delegate has the real `out`
  and `ref` parameters, and whatever it leaves in them reaches the caller.
- `Setup` takes a lambda that makes one setup and returns it, in the style of FluentRegistration. Only a complete setup
  can be returned, so a member that returns a value without `Returns`, `ReturnsUsing` or `Throws` is a compile error.
  A member that returns nothing is complete as it is, which allows the call. The lambda must be an inline expression
  lambda (DOPPEL001), so it makes exactly one setup.
- Each setup has exactly one response. Members that return a value take `Returns(value)`, `ReturnsUsing(function)`,
  `Throws(exception)`, `Throws<TException>()` or `ThrowsUsing(...)`, optionally after a `Callback`; a `Callback` alone
  returns the default value (null, zero, an empty collection or a completed task). Members that return nothing take
  `Callback`, `Throws`, `Throws<TException>()` or `ThrowsUsing`, or nothing.
- `Throws(exception)` throws the same instance on every call, `Throws<TException>()` a new one, and `ThrowsUsing` the one
  a function makes: `ThrowsUsing(() => new X())`, or `ThrowsUsing((a, b) => new X(a, b))` from the call's arguments.
  On async members (`Task`, `ValueTask`, with or without a result) every form returns a faulted task instead of
  throwing.
- The latest matching setup wins, so a specific setup goes after a general one, and a new setup replaces an old one.
- A setup of a generic method also matches calls whose reference type arguments derive from the setup's, as in Moq:
  `b.Save<ConsentTemplate>(...)` matches `Save<CustomConsentTemplate>(...)`, and so does `Verify`. Value type arguments
  must be the same. Where the type argument is in the result, a `Returns` value applies to such a call only if it fits
  the call's result type, and `ReturnsUsing` only to calls with the setup's own type arguments; otherwise the call gets
  no answer from that setup.
- `Returns` takes a value, `null` included. `ReturnsUsing` takes a delegate with exactly the member's parameters that
  runs on every call, such as `(a, b) => a + b`. The delegate type is generated for the member, so its parameter types
  are inferred and checked. `Callback` takes a delegate with the member's parameters too, and runs before the response
  on every matching call: `b.Save(Any<User>()).Callback(u => saved = u).Returns(true)`.
- Async members (`Task`, `Task<T>`, `ValueTask`, `ValueTask<T>`) are set up with the result, never a task.
  `Throws` on an async member returns a faulted task, and so does an exception thrown by a delegate.
- Properties are set up with `b.Name.Returns(...)` and `b.Name.Set(value)`, indexers with `b.Indexer(key).Returns(...)`
  and `b.Indexer(key).Set(value)`.
**Loose and strict**
- Loose mocks return default values for calls without a setup: `null`, zero, a completed task, or an empty collection
  (arrays, collection interfaces, `List<T>` and the like, `IAsyncEnumerable<T>`), also inside tasks. Their properties
  remember the values they are set to, and a getter setup takes precedence.
- Strict mocks throw a `MockException` for any call without a setup, including property setters. Allow those with
  `Setup(b => b.Name.Set(Any<string>()))`.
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

## HttpClient

The `Doppelganger.HttpClient` package mocks `HttpClient` the same way.

```csharp
var http = new HttpClientMock();

http.Setup(r => r.Get("users/1").Returns(HttpStatusCode.OK, new User(1, "Ada")));
http.Setup(r => r.Post("users", Any<CreateUser>(u => u.Name == "Bob")).Returns(HttpStatusCode.Created));
http.Setup(r => r.Put("users/1", new { name = "Ada L" }).Returns(HttpStatusCode.NoContent));
http.Setup(r => r.Delete(Any<string>()).Throws<HttpRequestException>());
http.Setup(r => r.Get("report").ReturnsUsing(url => new HttpResponseMessage(HttpStatusCode.OK) { Content = new StringContent("a,b") }));
http.Setup(r => r.Send(Any<HttpRequestMessage>(m => m.Headers.Authorization == null)).Returns(HttpStatusCode.Unauthorized));

var sut = new UserService(http.Instance);
await sut.Rename(1, "Ada L");

http.Verify(r => r.Put("users/1", Any<UpdateUser>()), Times.Once);
http.VerifyNoOtherCalls();
```

- `new HttpClientMock()`, or `new HttpClientMock(MockBehavior.Strict)`, creates a mock with `Instance`, `Setup`, `Verify`
  and `VerifyNoOtherCalls`, loose by default. `HttpClientMock http = new();` works too. `Instance` has the base address
  `http://localhost/`, and disposing it does nothing, so a mocked factory can hand it out again.
- Requests are `Get(url)`, `Delete(url)`, `Post(url, body)`, `Put(url, body)` and `Patch(url, body)`. A body is required:
  `Any<T>()` matches any JSON body of that type. `Send(Any<HttpRequestMessage>(...))` covers everything else, such
  as headers, other methods and bodies that are not JSON. It takes a matcher, never a plain request.
- A URL is absolute, or relative to `Instance.BaseAddress`, and is compared with the whole URL, query string included. A
  URL matcher gets the absolute URL, except `Is(url)` and `Not(url)`, which resolve like a plain URL: `Get(Not("health"))`
  matches any URL but the base address's `health`.
- A plain body is compared with the request's body as JSON, so records, classes and anonymous objects work. A body matcher
  gets the body deserialized to its type, and a body that can't be deserialized doesn't match. JSON uses the web defaults,
  as `ReadFromJsonAsync` does.
- Every request needs one response: `Returns(status)` with an empty body, `Returns(status, value)` with a JSON body,
  `ReturnsUsing` for anything else, or `Throws`, `Throws<TException>()` and `ThrowsUsing`, which fault the task. There is
  no `Returns(HttpResponseMessage)`, because a response can be read only once. `Callback` may come first.
- `ReturnsUsing`, `Callback` and `ThrowsUsing` take either the request member's parameters (`url` for `Get` and
  `Delete`, `(url, body)` with the deserialized body for `Post`, `Put` and `Patch`) or the `HttpRequestMessage`. A
  lambda with one untyped parameter gets the member's parameters, so on `Get` and `Delete` the request form is written
  `(HttpRequestMessage request) => ...`. The request's content is buffered, so the code under test and the delegates can
  all read it.
- The latest matching setup wins, and setups are not used up. Loose mocks answer requests without a setup with
  `404 Not Found`, and strict mocks throw a `MockException`.

## How it works

`Mock<T>`'s constructor is marked `[SimulacrumGenerator]`, so the Simulacra generator emits a simulacrum for every type it is
created with. The simulacrum's pipeline has a single behavior, `MockCore`, which `Mock<T>` creates and keeps next to the
`Instance`. It handles each call in this order:

1. While a setup or verification is recorded, the call is captured and returns a default value.
2. The call is recorded for verification.
3. The latest matching setup responds.
4. Event subscriptions are stored, for `Raise`.
5. Strict mocks throw. Loose mocks remember property values, or return defaults.

The Doppelganger generator finds every `Mock<T>` and emits the interface's members as C# 14
extension members on `IMockedMembers<T>`, with base interfaces getting their own. A generated member has the interface
member's signature and returns a setup typed with the member's result and a delegate for its exact signature
(`Func`/`Action`, or a generated delegate when there are `out` or `ref` parameters). Matchers push themselves onto
a per-thread list as the arguments are evaluated, and the member pairs them with its arguments by position, type and
placeholder value; `out` matchers are found by the variable they hand out. The generator also emits an interceptor
(`[InterceptsLocation]`) for each setup member call in a lambda, which tells the runtime which argument positions are
matchers before the call, so pairing never depends on the placeholder values. Once the lambda has returned, the setup is
recorded by calling the member on the mock with placeholder arguments, which finds the member without reflection
lookups.

Both generators write their code with [Scriban](https://github.com/scriban/scriban) templates, in each generator's
`Templates` folder: the C# side works out the names and types, and the template lays out the code. Scriban is compiled
into each generator from source (`PackageScribanIncludeSource`), with PolySharp supplying the attributes netstandard2.0
lacks, so neither package ships an extra assembly.

## Analyzer

`Doppelganger.Analyzers` ships inside the package. The types catch most mistakes, so it has two rules:

| Rule | Severity | Reports |
|---|---|---|
| `DOPPEL001` | Error | A `Setup` or `Verify` lambda with a block body, or not written inline, which could make more than one call. |
| `DOPPEL002` | Warning | `Any`, `Is`, `Not` or `Out` used anywhere but directly as an argument of the mock's members in a `Setup` or `Verify` lambda. |

## Not supported (yet)

Sequences of return values, setting up classes, recursive mocks, and mocks that implement more than one interface.
Anything Simulacra cannot generate (ref returns, `Span<T>` parameters, static abstract members)
is reported by its generator, and gets no generated member.

## Layout

| Project | |
|---|---|
| `src/Doppelganger` | The library. References Simulacra by project path. Packs the generator and the analyzer. |
| `src/Doppelganger.Generator` | Generates the members of each mocked interface for `Setup` and `Verify` (netstandard2.0). |
| `src/Simulacra`, `src/Simulacra.Generator` | The proxy runtime and its generator. See [its README](src/Simulacra/README.md). |
| `src/Doppelganger.Analyzers` | The Roslyn analyzer for `Setup` and `Verify` lambdas (netstandard2.0). |
| `src/Doppelganger.HttpClient` | `HttpClientMock`, packed as `Doppelganger.HttpClient`, which depends on `Doppelganger`. Nothing is generated. |
| `tests/Doppelganger.HttpClient.Tests` | Tests of the HttpClient mock. |
| `tests/Doppelganger.Tests` | Tests, with both generators and the analyzer referenced as analyzers. |
| `tests/Doppelganger.Generator.Tests` | Snapshot tests of the generated code, using Verify. Snapshots are in `Snapshots/`. |
| `tests/Doppelganger.Analyzers.Tests` | Runs the generator and analyzer over small compilations, and checks what does not compile. |
| `tests/Simulacra.Tests`, `tests/Simulacra.Generator.Tests` | Simulacra's own tests. |

Simulacra lives in this solution for now, so both are built and tested together. `dotnet pack Doppelganger.slnx` produces
two packages with the same version: `Simulacra` (runtime plus generator) and `Doppelganger` (library plus generator and analyzer), which
depends on `Simulacra`.
