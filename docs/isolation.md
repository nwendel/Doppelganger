# Isolation

Reference the `Doppelganger.Isolation` package to set up non-virtual members, mock sealed classes, and mock
[statics](#static-members) and [extension methods](#extension-methods). A class mock is then created like any other
mock, with `new Mock<T>()`, and none of the class's constructors runs, so a class with many dependencies needs no
arguments.

```csharp
var repository = new Mock<InvoiceRepository>();

// Load is not virtual
repository.Setup(b => b
    .Load(42)
    .Returns(invoice));

// TaxTable is sealed
var taxes = new Mock<TaxTable>();
taxes.Setup(b => b
    .Rate("standard")
    .Returns(0.25m));

new BillingService(repository.Instance, taxes.Instance).Bill(42);

repository.Verify(c => c.MarkSent(42), t => t.Once);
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
[Not supported](#not-supported) below, such as `Equals`, `GetHashCode` and `ToString`, which keep their implementation so a mock works as a dictionary key. An override that
reads a field, such as `GetHashCode() => _name.GetHashCode()`, throws a `NullReferenceException` on a mock.

Without the package, no setup members are generated for non-virtual members, so setting one up doesn't compile.
Mocking a sealed class doesn't compile either (`SIMULACRA003`).

## Static members

`StaticMock<T>` mocks the statics of a type. A static class can't be a type argument, so it gets a generated mock
class instead, named after it: `FileStaticMock` for `File`. Both have the same typed `Setup` and `Verify` as `Mock<T>`.

```csharp
using var clock = new StaticMock<DateTime>();
clock.Setup(s => s
    .Now
    .Returns(new DateTime(2026, 11, 15)));

using var file = new FileStaticMock();
file.Setup(s => s
    .ReadAllText(Any<string>())
    .ReturnsUsing(path => $"template {path}"));
```

There is nothing to declare. Every static class in the test project's references, the code under test and the
framework, gets a mock class, if it has static methods or properties of its own: one with only extension methods or
constants gets none, nor does one marked `[EditorBrowsable(EditorBrowsableState.Never)]`, `[Experimental]` or obsolete
as an error. The test project's own static
classes, such as test data helpers, get none either. The mock class is in the static class's namespace, so
`FileStaticMock` is in `System.IO`, and two classes with the same name don't clash. Its setup members are generated once
the test project uses it. Nested and generic static classes get no mock class yet.
`StaticMock<File>` doesn't compile and points to `FileStaticMock` (`DOPPEL003`). Extension methods, classic `this` ones
too, aren't among its setup members: `EnumerableStaticMock` has `Range` but not `Any`. Set them up with
`SetupExtension` on a mock of the type they extend (see [Extension methods](#extension-methods)).

- A static mock is active in the test that created it, until it is disposed: in the test, and in awaits and
  `Task.Run` started from it, but not in other tests running in parallel (see
  [Scoped to the test](#scoped-to-the-test)). Always dispose it, usually with `using` (`DOPPEL005`).
- The mock answers every call the code under test makes to the type's statics: the code in the projects the test
  project references. A static with a matching setup returns what the setup says; one without returns the default on a
  loose mock and throws on a strict one. Every such call is recorded, so `Verify` and `VerifyNoOtherCalls` see it.
- Calls from other code run the real statics: the test itself, the test framework, .NET, NuGet packages, and calls
  made by reflection. So `DateTime.Now` in an assertion or a test helper is the real time, a `PathStaticMock` without
  setups returns `null` for the code under test's `Path.Combine` while `File.Exists`, which uses `Path` inside .NET,
  still works, and a call the code under test makes through other code, such as `DateTimeOffset.UtcNow`, which reads
  `DateTime.UtcNow` inside .NET, isn't mocked.
- When `Verify` fails for a static the test called itself, its message says so: `DateTime.Now was called once from
  the test itself, which isn't intercepted`.
- A method group counts as a call of the code that names it: in `paths.Where(File.Exists)` in the code under test,
  the calls LINQ makes go to the mock.
- `VerifyNoOtherCalls` covers every call the code under test made to the type's statics and static extension
  members.
- With several mocks of the same static active, the one created last that has a matching setup answers, and without
  one, the one created last.
- Create a static mock in each test, or in per-test setup such as the test class constructor, `InitializeAsync` or
  `[TestInitialize]`. One created in a class or collection fixture is shared by those tests: their calls add up, so
  `Verify` in one test also counts the calls of the others. Where the test framework doesn't tell which test is
  running (below), don't create it in an `async` method such as an async `InitializeAsync`: the mock is then only
  active until that method returns (`DOPPEL006`).

### Static extension members

C# 14 extension blocks can declare static members for a type, such as `static DateTime Tomorrow` in an
`extension(DateTime)` block, which code calls as `DateTime.Tomorrow`. A static mock of that type sets them up with
`SetupExtension` and `VerifyExtension`, the same verbs as for a mock's extension methods:

```csharp
using var clock = new StaticMock<DateTime>();
clock.SetupExtension(e => e
    .Tomorrow
    .Returns(new DateTime(2026, 1, 2)));

using var file = new FileStaticMock();
file.SetupExtension(e => e
    .ReadAllJson(Any<string>())
    .Returns("{}"));

new Report(folder).Print();

file.VerifyExtension(e => e.ReadAllJson("a.json"), t => t.Once);
file.VerifyNoOtherCalls();
```

There is nothing to declare, and no `using` is needed. `e.` lists the static extension members of the referenced
assemblies declared for exactly the mocked type, generated once the project creates a static mock of that type. They
behave like the type's own statics, on the same mock: the code under test's calls are answered by a setup or the default,
recorded, and covered by `VerifyNoOtherCalls` together with the own statics. The member's own code doesn't run for
them, so the statics it calls aren't called either. Values and matchers mix freely. A setter is set up and verified with `e => e.Name.Set(...)`, as for own statics.
Messages show the member on its declaring class, such as `DateTimeExtensions.Tomorrow`.

- Exact type only: an extension declared for `Stream` is on `StaticMock<Stream>`, not on a `StaticMock<MemoryStream>`.
- One with the name and parameters of one of the type's own statics isn't included: `DateTime.Now` calls the own static.
- Duplicates, and members marked hidden, `[Experimental]` or obsolete as an error, are handled as for extension
  methods ([DOPPEL007](diagnostics.md)).
- Not included: generic extension blocks, generic members, indexers, and the test project's own extension blocks.
- A static class without statics of its own gets no mock class, so static extension members declared for it can't be
  set up.

### Scoped to the test

When the test framework tells which test is running, a static mock is active anywhere in the test that created it, not
only in its async flow: in the test class constructor, the initializer, the test and its cleanup, including after an
`async` initializer that created it has returned. Other tests running in parallel still see the real statics.
Otherwise the mock follows the async flow that created it.

Two sources tell which test is running:

- xUnit v3, through its test context. A static mock created in a class fixture is active in every test of the class,
  and one created in a collection fixture in every test of the collection, shared by those tests.
- Microsoft.Testing.Platform, for frameworks that use its `TestExecution` API, which today is MSTest 4.5 and later,
  and only with its diagnostics on. A static mock created in a `ClassInitialize` or `AssemblyInitialize` is active in
  the tests when that method isn't `async`.

NUnit and TUnit have neither. For MSTest, add the `Microsoft.Testing.Extensions.OpenTelemetry` package to the test
project:

```xml
<PackageReference Include="Microsoft.Testing.Extensions.OpenTelemetry" Version="2.5.3" />
```

The isolation package's build targets turn the diagnostics on when that package is referenced (set
`DoppelgangerIsolationTestingPlatformDiagnostics` to `false` to opt out). No exporter or OpenTelemetry setup is needed:
the isolation package listens to the platform's test spans itself and doesn't record them.
Neither scope reaches work that doesn't flow the `ExecutionContext`, such as `ThreadPool.UnsafeQueueUserWorkItem`.

## Extension methods

`SetupExtension` and `VerifyExtension` set up and verify the extension methods the code under test calls on a mock's
`Instance`. They are on every mock, and `VerifyNoOtherCalls` covers both kinds of call. (Static extension members, such
as `DateTime.Tomorrow` from an `extension(DateTime)` block, are on the static mock of the type they extend: see
[Static extension members](#static-extension-members).)

```csharp
var numbers = new Mock<IEnumerable<int>>();
numbers.SetupExtension(e => e
    .Any()
    .Returns(true));

numbers.SetupExtension(e => e
    .Contains(3)
    .Returns(true));

new Report(numbers.Instance).Print();

numbers.VerifyExtension(e => e.Any(), t => t.Once);
numbers.VerifyNoOtherCalls();
```

There is nothing to declare, and no `using` is needed. `e.` lists every extension method of the referenced assemblies
that applies to the mocked type: those of the type itself, its interfaces and base classes, such as `Enumerable`'s for
a `Mock<IList<int>>` through `IEnumerable<int>`. They are generated once the project creates a mock of that type, and
the list is the same in every file of the project. The test project's own extension methods, such as test helpers,
aren't included, as for static class mocks.

- The mock answers the extension calls the code under test makes on its `Instance`, as it does for its own members:
  with a setup, or else the default (strict: an exception), and records them. The extension method's own code doesn't
  run.
- Called on anything else, such as a real list, or by other code, such as the test itself or .NET calling `Any()` on
  the mock, an extension method runs its real code, which calls the mock's own members, such as `GetEnumerator`. When
  `VerifyExtension` fails for a call the test made itself, its message says so, as for statics.
- Extension methods on `object`, such as an assertion library's `Should()`, are the exception: they run their real
  code on a mock until a `SetupExtension` or `VerifyExtension` lambda of that mock names them.
- A method group counts as a call of the code that names it, as for statics.
- Messages show extension calls as their class's static, such as `Enumerable.Contains<int>(2)`.
- Generic extension methods are included when the receiver gives all their type arguments: `Any<TSource>` on a
  `Mock<IList<int>>` is `Any()` with `TSource` as `int`, found through `IEnumerable<int>`. `Cast<TResult>` isn't.
- Classic `this` extension methods are included, and the instance methods and properties of C# 14 extension blocks.
  Extension properties can be set up for their getter.
- An extension method and a member of the mocked type can have the same name: `e.Count()` is `Enumerable.Count()`, and
  `b.Count` in `Setup` is `ICollection<int>.Count`. Of two extension methods with the same parameters for different
  receivers, such as `Enumerable.Any` and `Queryable.Any` on an `IQueryable<int>`, C# picks the more specific one, as
  on a real object.
- When two classes have an extension method with the same name and parameters for the same receiver type, the one
  imported where the project calls `SetupExtension` or `VerifyExtension` for the mocked type gets a setup member. When
  neither or both are, neither does, and a lambda that names it is reported ([DOPPEL007](diagnostics.md)).
- Extension methods marked `[EditorBrowsable(EditorBrowsableState.Never)]`, `[Experimental]` or obsolete as an error
  aren't included, nor are those of classes marked so.
- Arguments mix values and matchers only when all of them are matchers or none is: extension calls in lambdas aren't
  intercepted for their matcher positions yet. `out` arguments don't count.

Not supported: extension methods whose receiver is a type parameter (`this T value`) or a value type, type parameters
the receiver doesn't give, static extension members (those are on static mocks), extension operators and `ref struct`
types such as spans. Covariant calls aren't told apart: calling `Any<object>()` on a mocked `IEnumerable<string>`
reaches its `Any<string>()` setup.

## `out`, `ref` and `in` parameters

Non-virtual members, statics and extension members with `out`, `ref` and `in` parameters are set up and verified as on
any mock (see [parameter matching](parameter-matching.md#out-ref-and-in-parameters)): `out Out(value)` assigns a value,
`ref Ref(...)` matches one, and `ReturnsUsing`, `Callback` and `ThrowsUsing` take a lambda with the same parameters.

```csharp
using var numbers = new StaticMock<int>();
numbers.Setup(s => s
    .TryParse("forty-two", out Out(42))
    .Returns(true));

using var rates = new StaticMock<ExchangeRates>();
rates.Setup(s => s
    .TryRate(Any<string>(), out _)
    .ReturnsUsing((string currency, out decimal rate) =>
    {
        rate = currency == "SEK" ? 11m : 1m;
        return true;
    }));

// Renumber is not virtual
var repository = new Mock<InvoiceRepository>();
repository.Setup(b => b
    .Renumber(ref Ref(Any<int>()))
    .Callback((ref int id) => id += 1000));

var shape = new Mock<IShape>();
shape.SetupExtension(e => e
    .TryDescribe("big", out Out("a big one"))
    .Returns(true));
```

- A mocked call without a matching setup assigns its `out` arguments their defaults and leaves `ref` arguments as they
  are, as on any mock.
- A static or an extension method that runs its real code, as when other code calls it, assigns them itself.
- An `in` or `ref readonly` argument is matched, never assigned.

## Generic methods

Non-virtual generic methods, those of sealed classes, and generic statics are set up per type argument, as on any mock
(see [generic methods](setup/methods.md#generic-methods)): a setup for `Save<Template>(...)` also matches
`Save<CustomTemplate>(...)` when `CustomTemplate` derives from `Template`.

```csharp
// Save and Count are not virtual
var store = new Mock<TemplateStore>();
store.Setup(b => b
    .Save(Any<Template>())
    .Returns(true));

store.Setup(b => b
    .Count<Template>()
    .Returns(1));

store.Setup(b => b
    .Count<int>()
    .Returns(100));

// returns true
store.Instance.Save(new CustomTemplate("reminder"));

using var rates = new StaticMock<ExchangeRates>();
rates.Setup(s => s
    .Parse<decimal>(Any<string>())
    .Returns(1.5m));
```

- Each call is matched against the type arguments it was made with, also when the code under test makes it with
  reference types that share one compiled method, such as `Count<string>()` and `Count<Template>()`.
- A call with a type argument that no setup matches, such as `Parse<string>` above, gets the default, as a static
  without a setup does.

## Generic classes

The non-virtual members of a generic class, those of a sealed generic class, the members a class inherits from a
generic base, and the statics of a generic type are mocked like any others. A mock is of one instantiation, such as
`Cache<int>`: calls on other instances, and of other instantiations, run the real code.

```csharp
// Cache<T> is sealed
var cache = new Mock<Cache<int>>();
cache.Setup(c => c
    .Get("answer")
    .Returns(42));

// Customers derives from Repository<Customer>, whose Find isn't virtual
var customers = new Mock<Customers>();
customers.Setup(c => c
    .Find(1)
    .Returns(new Customer("Ada")));

// Defaults<string>.Value still runs the real code
using var defaults = new StaticMock<Defaults<int>>();
defaults.Setup(s => s
    .Value
    .Returns(7));
```

- Instantiations with reference types share one compiled method, such as `Cache<string>` and `Cache<Template>`; each
  mock still only answers its own.
- A generic method of a generic class is set up per type argument, as [above](#generic-methods).
- In generic code, such as `new StaticMock<Defaults<T>>()` in a generic helper, no setup members are generated.

## Not supported

- Constructors (`new Mailer()`)
- Static fields and static events ([DOPPEL009](diagnostics.md))
- Private members
- Generic extension blocks and generic static extension members
- Indexers with `ref`, `out` or `in` parameters
- `Equals`, `GetHashCode` and `ToString`
- Sealed classes in `System.Private.CoreLib`

## Platforms

| Runtime | |
|---|---|
| `win-x64` | ✓ |
| `win-arm64` | ✓ |
| `linux-x64` | ✓ |
| `linux-arm64` | ✓ |
| `linux-musl-x64` | ✓ |
| `osx-x64` | ✓ |
| `osx-arm64` | ✓ |
| `linux-musl-arm64` | Not yet |

Tested with VSTest, and with Microsoft.Testing.Platform and MSTest 4.5.

## How it works

The package adds a startup hook to the test project's `runtimeconfig.json`. Before the tests start, the hook attaches
a profiler to the test process. Before any test runs, the profiler rewrites the members of the mocked classes that a
subclass can't override, so that calls on a mock's `Instance` go to the mock.

The code under test is the projects the test project references; the build targets write their names, and the test
project's, into the test assembly. Before any test runs, the statics and extension methods of the types the project
mocks are prepared: where the code under test calls one, or takes it as a method group, the profiler marks that call,
and only marked calls reach a mock. The test project's calls get a mark of their own, so they run the real code but
are counted for `Verify`'s message. Methods of either that call a mocked type aren't inlined during the test run. NuGet
packages are never code under test, even ones you wrote, so a test project needs a project reference to the code it
mocks statics for.

No environment variables or runsettings are needed.

The package's build targets also set the MSBuild property `SimulacraIsolatedProxies` to `true`, which is what turns
class mocks into the kind described above. Code under test that uses Simulacra.Isolation itself, for example through a
caching library built on it, brings that package along without the property, so a test project that only references
Doppelganger keeps its class mocks as they are.

It works the same with Hot Reload switched on for the run, as Rider does for Debug builds, and under a debugger with
Edit and Continue. Actually applying an edit while the tests run is the exception: see Troubleshooting.

## Troubleshooting

If the profiler can't attach, or can't rewrite the code it needs to, the tests still start, and every mock that needs it
throws a `MockException` with the reason: when a static mock is created, set up or verified, and when a mock is
created of a sealed class, a class with non-virtual members, or a type with extension methods the code under test calls.

| Message | Cause |
|---|---|
| The isolation startup hook did not run | The package's build targets weren't imported. |
| The isolation profiler could not attach ... No profiler for ... | The platform isn't supported. |
| The isolation profiler could not attach ... | Something else in the process, such as another profiler, prevented it. |
| Hot Reload or Edit and Continue changed code in this process ... | An edit was applied while the tests ran. Rewriting changes an assembly in ways an edit doesn't expect, so the edited code may fail to run, and mocks can't be relied on after it. Run the tests again. |
| The isolation profiler can't rewrite ... Hot Reload can edit that module ... this one has already run | With Hot Reload on, a method can only be rewritten before its first call. Mocks arrange that before any test runs, so this only happens to code that ran earlier than that, such as from a module initializer. Run the tests without Hot Reload, or build them in Release. |
| The runtime refused to let the isolation profiler rewrite ... / The isolation profiler failed to rewrite ... | A method couldn't be rewritten, so its calls run unchanged. Please report it, with the method's module and token from the message. |
