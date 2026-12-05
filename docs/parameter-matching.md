# Parameter matching

Use plain values or matchers from `Arguments` as the arguments of a setup or verification. They mix freely.

```csharp
using static Doppelganger.Arguments;

dispenser.Setup(b => b
    .Dispense("Dark", Any<int>())
    .Returns(true));
```

## Values

A plain value matches arguments that are equal to it. Collections match by their elements.

```csharp
calculator.Setup(b => b
    .Add(1, 2)
    .Returns(3));

calculator.Setup(b => b
    .Sum(new[] { 1, 2 })
    .Returns(3));
```

## Matchers

| Matcher | Matches |
|---|---|
| `Any<T>()` | Any value, including `null` |
| `Any<T>(predicate)` | Values for which `predicate` is true |
| `Not(value)` | Values not equal to `value` |

```csharp
calculator.Setup(b => b
    .Add(Any<int>(), 2)
    .Returns(0));

calculator.Setup(b => b
    .Add(Any<int>(v => v > 10), 2)
    .Returns(1));

calculator.Setup(b => b
    .Add(Not(0), 2)
    .Returns(2));
```

Use a predicate for everything else, such as ranges, sets or patterns:

```csharp
users.Setup(b => b
    .Find(Any<string>(name => name.StartsWith("A")))
    .Returns(ada));
```

### Derived types

A matcher of a derived type only matches arguments of that type:

```csharp
// Execute(Command command)

// only SaveCommands
bus.Setup(b => b
    .Execute(Any<SaveCommand>())
    .Returns(true));

bus.Setup(b => b
    .Execute(Any<SaveCommand>(c => c.Name == "a"))
    .Returns(true));
```

## Optional and `params` parameters

An optional parameter left out matches its default value. A `params` parameter takes its elements, as in a call.

```csharp
// Authenticate(params string[] factors)

// exactly two factors
auth.Setup(b => b
    .Authenticate("password", Any<string>())
    .Returns(true));

// none
auth.Setup(b => b
    .Authenticate()
    .Returns(false));

// any
auth.Setup(b => b
    .Authenticate(Any<string[]>())
    .Returns(true));
```

## `out`, `ref` and `in` parameters

| Parameter | Write |
|---|---|
| `out` | `out _` to leave it alone, or `out Out(value)` to assign `value` |
| `ref` | `ref local` to match its value, `ref Ref(value)` or `ref Ref(Any<T>())` |
| `in` | A value or a matcher, as for any parameter |

## Where matchers work

Write matchers directly as the arguments of the call in the lambda. Anywhere else they return a placeholder, so the
analyzer warns ([DOPPEL002](diagnostics.md)):

```csharp
// ✓
calculator.Setup(b => b
    .Add(Any<int>(), 1)
    .Returns(1));

// ✗ DOPPEL002
calculator.Setup(b => b
    .Add(1, 2)
    .Returns(Any<int>()));
```
