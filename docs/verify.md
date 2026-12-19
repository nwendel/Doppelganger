# Verify interactions

Use `mock.Verify(c => c.Method(...), t => ...)` to check how many times a call was made.

```csharp
dispenser.Verify(c => c.Dispense("Dark", 4), t => t.Once);
```

The lambda is written as in a setup, without a response. Arguments are [values or matchers](parameter-matching.md).

## Times

| | Expects |
|---|---|
| `t => t.Never` | No calls |
| `t => t.Once` | Exactly one call |
| `t => t.Exactly(n)` | Exactly `n` calls |
| `t => t.AtLeast(n)` | `n` calls or more |
| `t => t.AtMost(n)` | `n` calls or fewer |

## Properties and indexers

```csharp
// getter
calculator.Verify(c => c.Name, t => t.Once);

// setter
calculator.Verify(c => c.Name.Set("total"), t => t.Once);

calculator.Verify(c => c.Indexer(0), t => t.Never);
calculator.Verify(c => c.Indexer(0).Set(Any<int>()), t => t.Once);
```

## No other calls

Use `VerifyNoOtherCalls()` to check that every call was matched by an earlier `Verify`.

```csharp
dispenser.Verify(c => c.Dispense("Dark", Any<int>()), t => t.Exactly(2));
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
