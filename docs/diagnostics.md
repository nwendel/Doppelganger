# Diagnostics

Doppelganger reports mistakes at compile time where it can.

## Usage

| Rule | Severity | Description |
|---|---|---|
| `DOPPEL001` | Error | A `Setup` or `Verify` lambda, or a `SetupExtension` or `VerifyExtension` lambda, isn't an inline expression lambda. |
| `DOPPEL002` | Warning | A matcher (`Any`, `Not`, `Out`) is used outside the arguments of the call in a `Setup`, `Verify`, `SetupExtension` or `VerifyExtension` lambda. |

```csharp
mock.Setup(b => { return b.Add(1, 2).Returns(3); });   // DOPPEL001
mock.Setup(b => b.Add(1, 2).Returns(Any<int>()));      // DOPPEL002
calculator.Add(Any<int>(), 1);                         // DOPPEL002
```

## Static mocks

A static class can't be a type argument, so Doppelganger.Isolation generates a mock class for it instead, such as
`FileStaticMock` for `File`.

| Rule | Severity | Description |
|---|---|---|
| `DOPPEL003` | Warning | `StaticMock<T>` names a static class: use its generated mock class instead. |

```csharp
using var file = new StaticMock<File>();     // CS0718, and DOPPEL003: use new FileStaticMock()
using var file = new FileStaticMock();       // fine
```

The compiler reports `StaticMock<File>` as `CS0718` (static types can't be type arguments), which an analyzer can't
suppress or reword. `DOPPEL003` appears beside it as a warning, so the build fails once, on the compiler's error, and
the warning says what to write instead.

`DOPPEL004` is no longer used: it reported mock class declarations that couldn't be generated, and mock classes aren't
declared any more.

Two kinds of statics can't be mocked yet:

| Rule | Severity | Description |
|---|---|---|
| `DOPPEL008` | Error | `StaticMock<T>` names a generic type, such as `List<int>`. |
| `DOPPEL009` | Warning | A static mock's `Setup` or `Verify` lambda names a static event. Static events get no setup member, so the lambda doesn't compile (`CS1061`); the warning says why. |

```csharp
using var list = new StaticMock<List<int>>();                       // DOPPEL008
console.Verify(s => s.CancelKeyPress, Times.Once);                  // CS1061, and DOPPEL009
```

Setups on the generated mocks are typed like `Mock<T>`'s, so the compiler catches the rest.

A static mock replaces statics for its whole async flow until it is disposed, so it must be disposed:

| Rule | Severity | Description |
|---|---|---|
| `DOPPEL005` | Warning | A `StaticMock<T>` or generated static class mock isn't created with `using`, isn't disposed in the method that keeps it in a local, or is stored in a field of a class that isn't disposable. A mock passed on or returned isn't reported. |
| `DOPPEL006` | Warning | A static mock is created in an `async` method, such as an async `InitializeAsync`, and kept in a field or returned. Unless the test framework tells which test is running (xUnit v3, or MSTest with the platform's diagnostics), it is only active until that method returns; create it in the test or the test class constructor. |

```csharp
var clock = new StaticMock<DateTime>();          // DOPPEL005
using var clock = new StaticMock<DateTime>();    // fine
```

## Extension methods

`SetupExtension` and `VerifyExtension` lambdas get the extension methods of every referenced assembly, whether a
`using` imports them or not, and on a static mock the static extension members declared for its type. Two classes can
have an extension member with the same name and parameters for the same type, which would make the setup member
ambiguous.

| Rule | Severity | Description |
|---|---|---|
| `DOPPEL007` | Warning | A `SetupExtension` or `VerifyExtension` lambda, of a mock or a static mock, names an extension method or static extension member that got no setup member, because two classes have one with that name and the same parameters, and neither or both are imported where the project calls `SetupExtension` or `VerifyExtension` for the mocked type. The message names both classes. |

```csharp
shape.SetupExtension(e => e.Tag().Returns("a"));    // CS1061, and DOPPEL007: First.Extensions and Second.Extensions each have a Tag
clock.SetupExtension(e => e.Tag.Returns("a"));      // the same for a static extension property Tag declared twice for DateTime
```

Import the namespace of the one the code under test calls in the test file (`using Library.First;`). `DOPPEL007`
comes from the source generator, which knows which extension members got a setup member.

## Mock creation

Reported at a `new Mock<T>(...)` when `T` can't be mocked.

All are errors.

| Rule | Description |
|---|---|
| `SIMULACRA001` | A member of `T` isn't supported: ref returns, `Span<T>` and other ref struct parameters, pointers, static abstract members. |
| `SIMULACRA002` | `T` is a `private` or `protected` nested type. The code that creates the mock can see it, but the generated mock class can't. |
| `SIMULACRA003` | `T` is a sealed class (without Doppelganger.Isolation) or a record. |
| `SIMULACRA004` | `new Mock<T>()` uses a type parameter, in a method without `[SimulacrumGenerator]`. |
| `SIMULACRA005` | The class has no constructor the mock can call. With Isolation, only a non-sealed class needs one, and it never runs. |
| `SIMULACRA006` | A class is mocked without `x => x.New(...)`, and Isolation isn't referenced. |

```csharp
new Mock<Repository>();                       // SIMULACRA006
new Mock<Repository>(x => x.New("Server=.")); // fine
```

## Compiler errors

Since the setup members have the mocked type's signatures, the compiler catches the rest:

```csharp
mock.Setup(b => b.Add(1, 2));                  // CS0266: no response for a member that returns a value
mock.Setup(b => b.Add(1, "2").Returns(3));     // CS1503: wrong argument type
mock.Setup(b => b.Add(1, 2).Returns("3"));     // CS1503: wrong return type
repository.Setup(b => b.Connect());            // CS1061: Connect isn't virtual, and Isolation isn't referenced
```
