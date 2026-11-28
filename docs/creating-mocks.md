# Creating mocks

Use `new Mock<T>()` to create a mock, and pass `Instance` to the code under test.

```csharp
var dispenser = new Mock<IChocolateDispenser>();
var shop = new ChocolateShop(dispenser.Instance);
```

Target-typed `new()` works too:

```csharp
private readonly Mock<IChocolateDispenser> _dispenser = new();
```

## Behavior

Pass a `MockBehavior` to choose what happens to calls without a setup.

```csharp
var loose = new Mock<IChocolateDispenser>();                        // returns defaults
var strict = new Mock<IChocolateDispenser>(MockBehavior.Strict);    // throws a MockException
```

| | `Loose` (default) | `Strict` |
|---|---|---|
| Method without a setup | Returns `null`, `0`, `false`, a completed task or an empty collection | Throws |
| Property setter without a setup | Stores the value for the getter | Throws |
| Event subscription | Works | Works |

## Interfaces

Any interface can be mocked, including generic interfaces and interfaces that inherit others.

```csharp
var repository = new Mock<IRepository<Customer>>();
```

## Delegates

Use `Invoke` to set up and verify a delegate mock. `Instance` is the delegate.

```csharp
var resolve = new Mock<Func<string, int>>();
resolve.Setup(x => x.Invoke("Dark").Returns(1));

var parser = new Parser(resolve.Instance);    // a Func<string, int>

resolve.Verify(x => x.Invoke(Any<string>()), Times.Once);
```

## Classes

Use `x => x.New(...)` to choose the constructor a class mock runs. `New` has the constructor's own parameters, with one
overload per constructor.

```csharp
public class Repository
{
    public Repository() { }
    public Repository(string connectionString) { }

    public virtual Customer? Load(int id) => ...;
    public void Connect() { }
}

var repository = new Mock<Repository>(x => x.New("Server=."));
var other = new Mock<Repository>(x => x.New(), MockBehavior.Strict);

repository.Setup(b => b.Load(1).Returns(customer));    // virtual: ✓
repository.Setup(b => b.Connect());                    // not virtual: ✗ doesn't compile
```

- `new Mock<Repository>()` doesn't compile: a class mock always names its constructor. With
  [Isolation](isolation.md) it is the other way round: a class mock is created with `new Mock<Repository>()`, and no
  constructor runs.
- Only `virtual`, `abstract` and `override` members can be set up. Other members run the class's own code.
- Virtual calls made by the constructor go to the mock, before any setup exists.

To mock non-virtual members and sealed classes, use [Isolation](isolation.md).

## Generic helpers

Mark a generic method that creates a `Mock<T>` of its type parameter with `[SimulacrumGenerator]`
(`using Simulacra;`), so each caller's mock is generated.

```csharp
[SimulacrumGenerator]
private static Mock<T> StrictMock<T>() where T : class => new(MockBehavior.Strict);

var dispenser = StrictMock<IChocolateDispenser>();
dispenser.Setup(b => b.Dispense("Dark", 1).Returns(true));
```

A helper like this, which calls `new Mock<T>()`, can't create class mocks: a class mock has to name its constructor
(`SIMULACRA006`). With [Isolation](isolation.md) it can.

## What can't be mocked

- Structs, enums, static classes and records. The statics of a type or a static class are mocked with
  [Isolation](isolation.md#static-members) instead
- Sealed classes, without [Isolation](isolation.md)
- Several interfaces in one mock
- Protected and private members, and calling a class member's own implementation from a setup
- Members with ref returns, `Span<T>` parameters or pointers

See [Diagnostics](diagnostics.md) for the error each one gives.
