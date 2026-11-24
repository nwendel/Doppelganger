# Diagnostics

Doppelganger reports mistakes at compile time where it can.

## Usage

| Rule | Severity | Description |
|---|---|---|
| `DOPPEL001` | Error | A `Setup` or `Verify` lambda isn't an inline expression lambda. |
| `DOPPEL002` | Warning | A matcher (`Any`, `Not`, `Out`) is used outside the arguments of the call in a `Setup` or `Verify` lambda. |

```csharp
mock.Setup(b => { return b.Add(1, 2).Returns(3); });   // DOPPEL001
mock.Setup(b => b.Add(1, 2).Returns(Any<int>()));      // DOPPEL002
calculator.Add(Any<int>(), 1);                         // DOPPEL002
```

## Static mocks

Reported at an `[assembly: StaticMock(typeof(...))]` (Doppelganger.Isolation), which declares a mock class for a static
class, such as `FileMock` for `File`.

| Rule | Severity | Description |
|---|---|---|
| `DOPPEL003` | Error | The type isn't a static class, so it can be a type argument: use `StaticMock<T>` instead. |
| `DOPPEL004` | Error | No mock class is generated: the static class is generic or inaccessible, `Name` isn't a valid class name, another class's declaration already uses the name, or the class is already declared under another name. Declaring the same class again under the same name is fine and generates one mock. |

```csharp
[assembly: StaticMock(typeof(DateTime))]                              // DOPPEL003: use StaticMock<DateTime>
[assembly: StaticMock(typeof(File))]
[assembly: StaticMock(typeof(MyApp.IO.File))]                         // DOPPEL004: FileMock is taken
[assembly: StaticMock(typeof(MyApp.IO.File), Name = "MyFileMock")]    // fine
```

Setups on the generated mocks are typed like `Mock<T>`'s, so the compiler catches the rest.

A static mock replaces statics for its whole async flow until it is disposed, so it must be disposed:

| Rule | Severity | Description |
|---|---|---|
| `DOPPEL005` | Warning | A `StaticMock<T>` or generated static class mock isn't created with `using`, isn't disposed in the method that keeps it in a local, or is stored in a field of a class that isn't disposable. A mock passed on or returned isn't reported. |
| `DOPPEL006` | Warning | A static mock is created in an `async` method, such as an async `InitializeAsync`, and kept in a field or returned. It is only active until that method returns; create it in the test or the test class constructor. |

```csharp
var clock = new StaticMock<DateTime>();          // DOPPEL005
using var clock = new StaticMock<DateTime>();    // fine
```

## Mock creation

Reported at a `new Mock<T>(...)` when `T` can't be mocked.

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
