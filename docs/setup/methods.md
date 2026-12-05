# Methods

Use `mock.Setup(b => b.Method(...).Response)` to set up a method.

```csharp
dispenser.Setup(b => b
    .Dispense("Dark", 1)
    .Returns(true));
```

The latest setup that matches a call wins, so put general setups first:

```csharp
dispenser.Setup(b => b
    .Dispense(Any<string>(), Any<int>())
    .Returns(false));

// wins for Dark
dispenser.Setup(b => b
    .Dispense("Dark", Any<int>())
    .Returns(true));
```

## Returns

Use `.Returns(...)` to return a value, and `.ReturnsUsing(...)` to compute it from the arguments.

```csharp
calculator.Setup(b => b
    .Add(1, 2)
    .Returns(3));

calculator.Setup(b => b
    .Add(Any<int>(), Any<int>())
    .ReturnsUsing((x, y) => x + y));

calculator.Setup(b => b
    .Find("none")
    .Returns(null));
```

The lambda in `ReturnsUsing` has the method's parameters, so their types are inferred.

## Throws

Use `.Throws(...)` to throw an exception.

```csharp
// the same instance on every call
calculator.Setup(b => b
    .Add(0, 0)
    .Throws(new OverflowException()));

// a new instance on every call
calculator.Setup(b => b
    .Add(0, 0)
    .Throws<OverflowException>());

calculator.Setup(b => b
    .Add(Any<int>(), 0)
    .ThrowsUsing((x, y) => new ArgumentException($"{x}")));

calculator.Setup(b => b
    .Clear()
    .ThrowsUsing(() => new InvalidOperationException()));
```

## Callbacks

Use `.Callback(...)` to run code on every matching call, before the response.

```csharp
calculator.Setup(b => b
    .Add(Any<int>(), Any<int>())
    .Callback((x, y) => log.Add($"{x}+{y}"))
    .Returns(0));
```

On its own, `Callback` returns the default value.

## Void methods

A void method needs no response. The setup allows the call, which matters on a strict mock.

```csharp
calculator.Setup(b => b
    .Clear());

calculator.Setup(b => b
    .Clear()
    .Callback(() => cleared = true));

calculator.Setup(b => b
    .Clear()
    .Throws<InvalidOperationException>());
```

## Async methods

Set up `Task<T>` and `ValueTask<T>` methods with the result. `Throws` returns a faulted task.

```csharp
calculator.Setup(b => b
    .AddAsync(1, 2)
    .Returns(3));

calculator.Setup(b => b
    .AddAsync(0, 0)
    .Throws<TimeoutException>());

// Task: completes
calculator.Setup(b => b
    .SaveAsync());
```

## `out` and `ref` parameters

Use `out Out(value)` to assign an `out` parameter, and `ref Ref(value)` to match a `ref` parameter.

```csharp
calculator.Setup(b => b
    .TryParse("1", out Out(1))
    .Returns(true));

calculator.Setup(b => b
    .TryParse(Any<string>(), out _)
    .ReturnsUsing((string text, out int value) => int.TryParse(text, out value)));

// matches 5
calculator.Setup(b => b
    .Accumulate(ref Ref(5), 1)
    .Returns(true));

// matches anything
calculator.Setup(b => b
    .Accumulate(ref Ref(Any<int>()), 1)
    .Returns(true));
```

A `ReturnsUsing` or `Callback` lambda with `out` or `ref` parameters needs their types written out.

## Generic methods

A setup for `Save<Template>(...)` also matches `Save<CustomTemplate>(...)` when `CustomTemplate` derives from
`Template`.

```csharp
store.Setup(b => b
    .Save(Any<Template>())
    .Returns(true));

// returns true
store.Instance.Save(new CustomTemplate());
```

## Not supported

- Sequences of return values: use `ReturnsUsing` with your own counter.
- Recursive mocks: return another mock's `Instance`.
