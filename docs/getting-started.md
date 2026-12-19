# Getting started

Doppelganger needs the .NET 10 SDK. The setup members it generates are C# 14 extension members.

Add the `using` directives, or make them global in the test project:

```csharp
using Doppelganger;
using static Doppelganger.Arguments;
```

## Your first mock

```csharp
public interface IChocolateDispenser
{
    bool Dispense(string type, int amount);
}

// Create a mock
var dispenser = new Mock<IChocolateDispenser>();

// Setup: Dispense returns true for any Dark chocolate request
dispenser.Setup(b => b
    .Dispense("Dark", Any<int>())
    .Returns(true));

// Act: the code under test gets Instance
var shop = new ChocolateShop(dispenser.Instance);
bool sold = shop.Sell("Dark", 4);

// Verify
dispenser.Verify(c => c.Dispense("Dark", 4), t => t.Once);
```

## Three rules

**Setups are complete.** The response goes inside the lambda. A member that returns a value without `Returns`,
`ReturnsUsing` or `Throws` doesn't compile.

```csharp
// ✓
dispenser.Setup(b => b
    .Dispense("Dark", 1)
    .Returns(true));

// ✗ doesn't compile
dispenser.Setup(b => b
    .Dispense("Dark", 1));
```

**Setups are type checked.** The lambda sees the mocked type's own members, with the same signatures.

```csharp
// ✗ doesn't compile: "4" isn't an int
dispenser.Setup(b => b
    .Dispense("Dark", "4")
    .Returns(true));
```

**Verifications state a count.** `Verify` always takes a count, such as `t => t.Once`.

```csharp
dispenser.Verify(c => c.Dispense("Dark", 4), t => t.Once);
dispenser.Verify(c => c.Dispense("Milk", Any<int>()), t => t.Never);
```

## Next

- [Cheat sheet](cheat-sheet.md): every feature in one place
- [Creating mocks](creating-mocks.md)
