# Isolation

Reference the `Doppelganger.Isolation` package to set up non-virtual members and mock sealed classes. A class mock is
then created like any other mock, with `new Mock<T>()`, and none of the class's constructors runs, so a class with
many dependencies needs no arguments.

```csharp
var repository = new Mock<InvoiceRepository>();
repository.Setup(b => b.Load(42).Returns(invoice));     // Load is not virtual

var taxes = new Mock<TaxTable>();                         // TaxTable is sealed
taxes.Setup(b => b.Rate("standard").Returns(0.25m));

new BillingService(repository.Instance, taxes.Instance).Bill(42);

repository.Verify(c => c.MarkSent(42), Times.Once);
```

## Behavior

- All instance members of the class can be set up: non-virtual and sealed methods, properties, indexers and events,
  including those of base classes.
- Members without a setup behave as on any mock: a loose mock returns defaults, a strict mock throws. Non-virtual
  members no longer run the class's code.
- Only the mock's `Instance` is affected. Other instances of the class run the real code.
- No constructor runs, and neither do field initializers: `Instance`'s fields hold their defaults. A sealed class's
  `Instance` is an instance of the class itself, created the same way.
- `x => x.New(...)` isn't generated, so passing a constructor lambda doesn't compile.
- `[SimulacrumGenerator]` helpers that call `new Mock<T>()` can create class mocks too.

The members that still run the class's own code see those default fields. They are the ones listed under
[Not supported](#not-supported) below, such as generic methods and the members of generic classes, and `Equals`,
`GetHashCode` and `ToString`, which keep their implementation so a mock works as a dictionary key. An override that
reads a field, such as `GetHashCode() => _name.GetHashCode()`, throws a `NullReferenceException` on a mock.

Without the package, no setup members are generated for non-virtual members, so setting one up doesn't compile.
Mocking a sealed class doesn't compile either (`SIMULACRA003`).

## Static members

`StaticMock<T>` mocks the statics of a type. A static class can't be a type argument, so it gets a generated mock
class instead, named after it: `FileStaticMock` for `File`. Both have the same typed `Setup` and `Verify` as `Mock<T>`.

```csharp
using var clock = new StaticMock<DateTime>();
clock.Setup(s => s.Now.Returns(new DateTime(2026, 11, 15)));

using var file = new FileStaticMock();
file.Setup(s => s.ReadAllText(Any<string>()).ReturnsUsing(path => $"template {path}"));
```

There is nothing to declare. Every static class in the test project's references, the code under test and the
framework, gets a mock class, if it has static methods or properties of its own: one with only extension methods or
constants gets none, nor does one marked `[EditorBrowsable(EditorBrowsableState.Never)]`. The test project's own static
classes, such as test data helpers, get none either. The mock class is in the static class's namespace, so
`FileStaticMock` is in `System.IO`, and two classes with the same name don't clash. Its setup members are generated once
the test project uses it. Nested and generic static classes get no mock class yet.
`StaticMock<File>` doesn't compile and points to `FileStaticMock` (`DOPPEL003`).

- A static mock is active in the async flow that created it, until it is disposed: in the test, and in awaits and
  `Task.Run` started from it, but not in other tests running in parallel. Always dispose it, usually with `using`
  (`DOPPEL005`).
- A static is taken over once it has a setup. Statics without one run their real code, and `Verify` still counts them.
- Create a static mock in the test, or in the test class constructor (tested with xUnit v3). Don't create it in an
  `async` method such as an async `InitializeAsync`: the mock is only active until that method returns
  (`DOPPEL006`). An `InitializeAsync` that isn't `async` is fine. With MSTest and the test platform's diagnostics on
  (below), an async `TestInitialize` is fine too.

### Scoped to the test

When Microsoft.Testing.Platform identifies the running test, a static mock is active anywhere in the test that created
it, not only in its async flow: in the test class constructor, `TestInitialize`, the test and `TestCleanup`, including
after an `async` `TestInitialize` that created it has returned. Other tests running in parallel still see the real
statics. It falls back to the async flow when the platform doesn't identify the test.

The platform identifies the test for frameworks that use its `TestExecution` API, which today is MSTest 4.5 and
later, and only with its diagnostics on. Add the `Microsoft.Testing.Extensions.OpenTelemetry` package to the test
project:

```xml
<PackageReference Include="Microsoft.Testing.Extensions.OpenTelemetry" Version="2.5.3" />
```

The isolation package's build targets turn the diagnostics on when the package is referenced (set
`SimulacraIsolationTestingPlatformDiagnostics` to `false` to opt out). No exporter or OpenTelemetry setup is needed:
the isolation package listens to the platform's test spans itself and doesn't record them. xUnit v3, NUnit and TUnit don't use the API yet, so their static mocks follow the async flow.
Neither scope reaches work that doesn't flow the `ExecutionContext`, such as `ThreadPool.UnsafeQueueUserWorkItem`.

## Extension methods

`[assembly: MockExtensions(typeof(...))]` lets mocks set up and verify the extension methods of a static class, for
every mocked type they apply to. They read like the mocked type's own members:

```csharp
[assembly: MockExtensions(typeof(Enumerable))]

var numbers = new Mock<IEnumerable<int>>();
numbers.Setup(b => b.Any().Returns(true));
numbers.Setup(b => b.Contains(3).Returns(true));

new Report(numbers.Instance).Print();

numbers.Verify(b => b.Any(), Times.Once);
```

- An extension method is taken over for the mock's `Instance` only. Called on anything else, such as a real list, it
  runs its real code.
- As for statics, an extension method is taken over once it has a setup: a loose mock then returns defaults for calls
  without a matching setup, and a strict mock throws. Before its first setup it runs its real code, which calls the
  mocked type's own members, such as `GetEnumerator`. `Verify` counts its calls either way, from the mock's creation
  for the extension methods the test project's lambdas name.
- `Verify` and `VerifyNoOtherCalls` cover extension calls together with the mocked type's own members. Messages show
  them as their class's static, such as `Enumerable.Contains<int>(2)`.
- Generic extension methods are included when the receiver gives all their type arguments: `Any<TSource>` on a
  `Mock<IList<int>>` is `Any()` with `TSource` as `int`, found through `IEnumerable<int>`. `Cast<TResult>` isn't.
- Classic `this` extension methods are included, and the instance methods and properties of C# 14 extension blocks.
  Extension properties can be set up for their getter.
- An extension method doesn't get a setup member when it would make one of the mocked type's members ambiguous: a
  property and an extension method of the same name, such as `ICollection<int>.Count` and `Enumerable.Count()`, can't
  both be extension members of the mock, so `Count()` is left out for every `IEnumerable<int>` mock in a project that
  also mocks an `ICollection<int>`. A mocked type's own method wins over an extension method with the same
  parameters, as on a real object.
- Opting in `Enumerable` adds over a hundred overloads (`Where`, `First`, `Sum`, `Max`, ...) to every mock of an
  `IEnumerable<T>` or a type implementing one, for each element type, so IntelliSense in `Setup` and `Verify` lambdas
  gets long. Prefer opting in the classes the code under test actually calls.
- Arguments mix values and matchers only when all of them are matchers or none is: extension calls in lambdas aren't
  intercepted for their matcher positions yet.

Not supported: extension methods whose receiver is a type parameter (`this T value`) or a value type, type parameters
the receiver doesn't give, static extension members, extension operators, `ref`, `out` and `in` parameters and
`ref struct` types such as spans. Covariant calls aren't told apart: calling `Any<object>()` on a mocked
`IEnumerable<string>` reaches its `Any<string>()` setup.

## Not supported

- Constructors (`new Mailer()`)
- Static fields, and generic statics
- Private members
- Generic methods, and members of generic classes
- Members with `ref`, `out` or `in` parameters
- `Equals`, `GetHashCode` and `ToString`
- Sealed classes in `System.Private.CoreLib`

## Platforms

| Runtime | |
|---|---|
| `win-x64` | ✓ |
| `linux-x64` | ✓ |
| `linux-musl-x64` | ✓ |
| `osx-x64` | ✓ |
| `osx-arm64` | ✓ |
| `win-arm64`, `linux-arm64` | Not yet |

Tested with VSTest, and with Microsoft.Testing.Platform and MSTest 4.5.

## How it works

The package adds a startup hook to the test project's `runtimeconfig.json`. Before the tests start, the hook attaches
a profiler to the test process. When a mock is created, the profiler rewrites the members a subclass can't override,
so that calls on the mock's `Instance` go to the mock.

No environment variables or runsettings are needed.

## Troubleshooting

If the profiler can't attach, the tests still start, and the first mock that needs it throws an
`InvalidOperationException` with the reason.

| Message | Cause |
|---|---|
| The isolation startup hook did not run | The package's build targets weren't imported. |
| The isolation profiler could not attach ... No profiler for ... | The platform isn't supported. |
| The isolation profiler could not attach ... | Something else in the process, such as another profiler, prevented it. |
