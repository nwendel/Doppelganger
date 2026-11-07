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

## Mock creation

Reported at a `new Mock<T>(...)` when `T` can't be mocked.

| Rule | Description |
|---|---|
| `SIMULACRA001` | A member of `T` isn't supported: ref returns, `Span<T>` and other ref struct parameters, pointers, static abstract members. |
| `SIMULACRA002` | `T` is a `private` or `protected` nested type. The code that creates the mock can see it, but the generated mock class can't. |
| `SIMULACRA003` | `T` is a sealed class (without Doppelganger.Isolation) or a record. |
| `SIMULACRA004` | `new Mock<T>()` uses a type parameter, in a method without `[SimulacrumGenerator]`. |
| `SIMULACRA005` | The class has no constructor the mock can call. |
| `SIMULACRA006` | A class is mocked without `x => x.New(...)`. |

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
