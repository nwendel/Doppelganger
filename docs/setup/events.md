# Events

Use `mock.Raise(x => x.Event += null, arguments)` to raise an event.

```csharp
public interface ICalculator
{
    event EventHandler<int>? Calculated;
    event Action<string>? Logged;
}

calculator.Raise(x => x.Calculated += null, 42);
calculator.Raise(x => x.Logged += null, "hello");
```

For `(object sender, ...)` events, the sender is always the mock's `Instance`. Pass only the other arguments.

Events need no setup: subscribing and unsubscribing work on loose and strict mocks, and aren't counted by
`VerifyNoOtherCalls`.
