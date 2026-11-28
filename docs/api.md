# API reference

The public types, for looking up a signature. For how to use them, start with the [cheat sheet](cheat-sheet.md).

Everything is in the `Doppelganger` namespace. Import the matchers with `using static Doppelganger.Arguments;`.

## Mock&lt;T&gt;

A mock of an interface, delegate type or class.

```csharp
public sealed class Mock<T> where T : class
```

| Member | Description |
|---|---|
| `Mock(MockBehavior behavior = Loose)` | Creates a mock of an interface or delegate type, or with Isolation, of a class, without running a constructor. |
| `Mock(Func<IMockConstructors<T>, IConstructorCall<T>> constructor, MockBehavior behavior = Loose)` | Creates a mock of a class, running the constructor the lambda names: `x => x.New(...)`. Not with Isolation. |
| `T Instance` | The mocked object to pass to the code under test. |
| `void Setup(Func<IMockedMembers<T>, ICompletedSetup> setup)` | Sets up one call. |
| `void Verify(Func<IMockedMembers<T>, ICall> call, Times times)` | Checks how many times a call was made. |
| `void VerifyNoOtherCalls()` | Checks that every call was matched by an earlier `Verify`. |
| `void Raise(Action<T> subscription, params object?[] arguments)` | Raises an event: `Raise(x => x.Changed += null, args)`. |
| `void SetupExtension(Func<IMockedExtensions<T>, ICompletedSetup> setup)` | With Isolation: sets up one extension method called on `Instance`. |
| `void VerifyExtension(Func<IMockedExtensions<T>, ICall> call, Times times)` | With Isolation: checks how many times an extension method was called on `Instance`. |

`SetupExtension` and `VerifyExtension` are C# 14 extension members of `Mock<T>`, in Doppelganger.Isolation's
`MockExtensions`.

## MockBehavior

| Value | Calls without a setup |
|---|---|
| `Loose` | Return defaults. Properties remember what they are set to. The default. |
| `Strict` | Throw a `MockException`. |

## IMockedMembers&lt;T&gt;

What the `Setup` and `Verify` lambdas get. It has the members of `T`, with the same signatures:

| Member of `T` | In the lambda | Returns |
|---|---|---|
| Method that returns a value | `b.Add(1, 2)` | `ISetup<...>` |
| Method that returns `Task<T>` or `ValueTask<T>` | `b.AddAsync(1, 2)` | `ISetup<...>`, set up with `T` |
| Method that returns `void`, `Task` or `ValueTask` | `b.Clear()` | `IVoidSetup<...>` |
| Property | `b.Name` | `IPropertySetup<TValue>` |
| Indexer | `b.Indexer(key)` | `IIndexerSetup<...>` |
| Delegate | `b.Invoke(...)` | `ISetup<...>` or `IVoidSetup<...>` |

## IMockedExtensions&lt;T&gt;

What the `SetupExtension` and `VerifyExtension` lambdas get, with Isolation: every extension method of the referenced
assemblies that applies to `T`, with its signature after the receiver, set up like the members of `IMockedMembers<T>`.
See [Isolation](isolation.md#extension-methods).

## IMockConstructors&lt;T&gt;

What the constructor lambda of a class mock gets: one `New` method per accessible constructor of `T`, with that
constructor's parameters. `New` returns an `IConstructorCall<T>`. With Isolation, no `New` methods are generated.

```csharp
new Mock<Repository>(x => x.New("Server=."))
```

## ISetup&lt;TResult, TFunction, TAction, TThrowFunction&gt;

The setup of a member that returns a value. `TFunction`, `TAction` and `TThrowFunction` are delegates with the
member's parameters, so lambda parameter types are inferred.

| Method | Description |
|---|---|
| `Returns(TResult value)` | Returns `value`. |
| `ReturnsUsing(TFunction function)` | Returns what `function` computes from the call's arguments. |
| `Throws(Exception exception)` | Throws `exception`, the same instance every call. |
| `Throws<TException>()` | Throws a new `TException` every call. |
| `ThrowsUsing(TThrowFunction function)` | Throws what `function` creates from the call's arguments. |
| `ThrowsUsing(Func<Exception> function)` | Throws what `function` creates. |
| `Callback(TAction callback)` | Runs `callback` with the call's arguments, before the response. Can be followed by one of the methods above; on its own, the call returns the default. |

## IVoidSetup&lt;TAction, TThrowFunction&gt;

The setup of a member that returns `void`, `Task` or `ValueTask`, or of a setter. It's complete without a response.

| Method | Description |
|---|---|
| `Callback(TAction callback)` | Runs `callback` with the call's arguments. |
| `Throws(Exception exception)` | Throws `exception`, the same instance every call. |
| `Throws<TException>()` | Throws a new `TException` every call. |
| `ThrowsUsing(TThrowFunction function)` | Throws what `function` creates from the call's arguments. |
| `ThrowsUsing(Func<Exception> function)` | Throws what `function` creates. |

On async members, all `Throws` methods return a faulted task.

## IPropertySetup&lt;TValue&gt;

A property: an `ISetup` for the getter, plus:

| Method | Description |
|---|---|
| `Set(TValue value)` | The setter, called with `value`. Returns `IVoidSetup<Action<TValue>, Func<TValue, Exception>>`. |

## IIndexerSetup&lt;...&gt;

An indexer with its keys: an `ISetup` for the getter, plus `Set(TValue value)` for the setter.

## Arguments

| Method | Matches |
|---|---|
| `Any<T>()` | Any value of `T`, including `null`. |
| `Any<T>(Func<T, bool> predicate)` | Values of `T` that satisfy `predicate`. |
| `Not<T>(T value)` | Values not equal to `value`. |
| `ref T Out<T>(T value)` | For `out` parameters: `out Out(42)` assigns 42. |
| `ref T Ref<T>(T value)` | For `ref` parameters: `ref Ref(5)` matches 5, `ref Ref(Any<int>())` anything. |

## Times

| Member | |
|---|---|
| `Times.Never` | 0 times |
| `Times.Once` | Exactly once |
| `Times.Exactly(int count)` | Exactly `count` times |
| `Times.AtLeast(int count)` | `count` times or more |
| `Times.AtMost(int count)` | `count` times or fewer |

## MockException

Thrown when a verification fails, when a strict mock gets a call without a setup, or when a setup is invalid.

## Other interfaces

| Interface | |
|---|---|
| `ICompletedSetup` | A setup with a response, which `Setup` accepts. |
| `ICall` | A call, which `Verify` accepts. |
| `ICallbackSetup<...>`, `IResponseSetup<...>`, `IPropertySetter<...>`, `IIndexerSetter<...>` | Steps of the setups above. |
| `IConstructorCall<T>` | A constructor call, which `New` returns. |
| `IFluentInterface` | Hides `Equals`, `GetHashCode`, `GetType` and `ToString` from IntelliSense. |

For `HttpClientMock`, see [HttpClient](httpclient.md).
