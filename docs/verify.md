# Verify interactions

Use `mock.Verify(c => c.Method(...), times)` to check how many times a call was made.

```csharp
dispenser.Verify(c => c.Dispense("Dark", 4), Times.Once);
```

The lambda is written as in a setup, without a response. Arguments are [values or matchers](parameter-matching.md).

## Times

| | Expects |
|---|---|
| `Times.Never` | No calls |
| `Times.Once` | Exactly one call |
| `Times.Exactly(n)` | Exactly `n` calls |
| `Times.AtLeast(n)` | `n` calls or more |
| `Times.AtMost(n)` | `n` calls or fewer |

## Properties and indexers

```csharp
calculator.Verify(c => c.Name, Times.Once);                  // getter
calculator.Verify(c => c.Name.Set("total"), Times.Once);     // setter
calculator.Verify(c => c.Indexer(0), Times.Never);
calculator.Verify(c => c.Indexer(0).Set(Any<int>()), Times.Once);
```

## No other calls

Use `VerifyNoOtherCalls()` to check that every call was matched by an earlier `Verify`.

```csharp
dispenser.Verify(c => c.Dispense("Dark", Any<int>()), Times.Exactly(2));
dispenser.VerifyNoOtherCalls();
```

Event subscriptions aren't counted.

## Failures

A failed verification throws a `MockException` that lists every call the mock received:

```
Expected ICalculator.Add(1, Any<int>(b => b > 5)) to be called at least once, but it was called 0 times.
Calls made on the mock:
    ICalculator.Add(1, 3)
    ICalculator.Name = "x"
```
