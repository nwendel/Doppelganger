# API reference

The public types, for looking up a signature. For how to use them, start with the [cheat sheet](cheat-sheet.md).

Everything is in the `Doppelganger` namespace, except the generated static class mocks, which are in their static
class's namespace. Import the matchers with `using static Doppelganger.Arguments;`.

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
| `void Verify(Func<IMockedMembers<T>, ICall> call, Func<IVerifyTimes, Times> times)` | Checks how many times a call was made. |
| `void VerifyNoOtherCalls()` | Checks that every call was matched by an earlier `Verify`. |
| `void Raise(Action<T> subscription, params object?[] arguments)` | Raises an event: `Raise(x => x.Changed += null, args)`. |
| `void SetupExtension(Func<IMockedExtensions<T>, ICompletedSetup> setup)` | With Isolation: sets up one extension method called on `Instance`. |
| `void VerifyExtension(Func<IMockedExtensions<T>, ICall> call, Func<IVerifyTimes, Times> times)` | With Isolation: checks how many times an extension method was called on `Instance`. |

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
| Property | `b.Name` | `IPropertySetup<TValue>`; a get-only property `ISetup<...>`, a set-only one `IPropertySetter<TValue>` |
| Indexer | `b.Indexer(key)` | `IIndexerSetup<...>`; a get-only indexer `ISetup<...>`, a set-only one `IIndexerSetter<...>` |
| Delegate | `b.Invoke(...)` | `ISetup<...>` or `IVoidSetup<...>` |

## IMockedExtensions&lt;T&gt;

What the `SetupExtension` and `VerifyExtension` lambdas get, with Isolation: every extension method of the referenced
assemblies that applies to `T`, with its signature after the receiver, set up like the members of `IMockedMembers<T>`.
See [Isolation](isolation.md#extension-methods).

## StaticMock&lt;T&gt;

With Isolation: a mock of the statics of `T`, such as `DateTime`. See [Isolation](isolation.md#static-members).

```csharp
public sealed class StaticMock<T> : IDisposable
```

| Member | Description |
|---|---|
| `StaticMock(MockBehavior behavior = Loose)` | Creates a mock, active in the test or async flow that creates it. A generic `T` is mocked as that one instantiation, such as `Defaults<int>`. |
| `void Setup(Func<IMockedStatics<T>, ICompletedSetup> setup)` | Sets up one static. |
| `void Verify(Func<IMockedStatics<T>, ICall> call, Func<IVerifyTimes, Times> times)` | Checks how many times a static was called. |
| `void SetupExtension(Func<IMockedStaticExtensions<T>, ICompletedSetup> setup)` | Sets up one static extension member declared for `T`. |
| `void VerifyExtension(Func<IMockedStaticExtensions<T>, ICall> call, Func<IVerifyTimes, Times> times)` | Checks how many times a static extension member declared for `T` was called. |
| `void VerifyNoOtherCalls()` | Checks that every call the code under test made to a static or static extension member of the type was matched by an earlier `Verify` or `VerifyExtension`. |
| `void Dispose()` | Ends the mock: the statics run their real code again. |

`IMockedStatics<T>` is what the `Setup` and `Verify` lambdas get: the statics of `T`, with the same signatures, set up
like the members of `IMockedMembers<T>`. `IMockedStaticExtensions<T>` is what the `SetupExtension` and
`VerifyExtension` lambdas get: the static extension members of the referenced assemblies declared for exactly `T`, such
as those of an `extension(DateTime)` block, set up the same way. See
[Isolation](isolation.md#static-extension-members).

## Static class mocks

With Isolation: a mock of the statics of a static class, which can't be a type argument. It is generated in the static
class's namespace and named after it, such as `System.IO.FileStaticMock` for `File`, and has the same members as
`StaticMock<T>`. The `Setup` and `Verify` lambdas get its nested `Members` class, the `SetupExtension` and
`VerifyExtension` lambdas `IMockedStaticExtensions<FileStaticMock.Members>`, where `Members` stands for the static class.

```csharp
internal sealed partial class FileStaticMock : StaticClassMock<FileStaticMock.Members>
```

| Member | Description |
|---|---|
| `FileStaticMock(MockBehavior behavior = Loose)` | Creates a mock, active in the test or async flow that creates it. |
| `Setup`, `Verify`, `SetupExtension`, `VerifyExtension`, `VerifyNoOtherCalls`, `Dispose` | As on `StaticMock<T>`. |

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

`Returns`, `ReturnsUsing`, `Throws` and `ThrowsUsing` also take a count as a last argument, such as
`Returns(503, t => t.Exactly(3))`, and then answer only that many calls. They return an `ICountedSetup`, which has
`ThenReturns`, `ThenReturnsUsing`, `ThenThrows` and `ThenThrowsUsing`, with or without a count. Once every counted
response is used up, calls fall through to an earlier setup or the mock's default.

## IVoidSetup&lt;TAction, TThrowFunction&gt;

The setup of a member that returns `void`, `Task` or `ValueTask`, or of a setter. It's complete without a response.

| Method | Description |
|---|---|
| `Callback(TAction callback)` | Runs `callback` with the call's arguments. |
| `Throws(Exception exception)` | Throws `exception`, the same instance every call. |
| `Throws<TException>()` | Throws a new `TException` every call. |
| `ThrowsUsing(TThrowFunction function)` | Throws what `function` creates from the call's arguments. |
| `ThrowsUsing(Func<Exception> function)` | Throws what `function` creates. |
| `Times(Func<ISetupTimes, Times> times)` | Lets the next `times` calls run. |

On async members, all `Throws` methods return a faulted task.

`Callback`, `Throws` and `ThrowsUsing` also take a count as a last argument, such as `Throws<IOException>(t => t.Once)`.
Counted steps and `Times` return an `ICountedVoidSetup`, which has `ThenCallback`, `ThenThrows`, `ThenThrowsUsing` and
`ThenTimes`.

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

`Verify` takes a `Func<IVerifyTimes, Times>` and counted responses a `Func<ISetupTimes, Times>`. A setup count is only
`Once` or `Exactly`.

| Member | |
|---|---|
| `t => t.Never` | 0 times |
| `t => t.Once` | Exactly once |
| `t => t.Exactly(int count)` | Exactly `count` times |
| `t => t.AtLeast(int count)` | `count` times or more |
| `t => t.AtMost(int count)` | `count` times or fewer |

## MockException

Thrown when a verification fails, when a strict mock gets a call without a setup, or when a setup is invalid.

## Other interfaces

| Interface | |
|---|---|
| `ICompletedSetup` | A setup with a response, which `Setup` accepts. |
| `ICall` | A call, which `Verify` accepts. |
| `ICallbackSetup<...>`, `IResponseSetup<...>`, `IPropertySetter<...>`, `IIndexerSetter<...>` | Steps of the setups above. |
| `IConstructorCall<T>` | A constructor call, which `New` returns. |
| `IMockedStaticClass` | Implemented by the `Members` class of a generated static class mock. |
| `StaticClassMock<TMembers>` | The base class of the generated static class mocks. |
| `IFluentInterface` | Hides `Equals`, `GetHashCode`, `GetType` and `ToString` from IntelliSense. |

For `HttpClientMock`, see [HttpClient](httpclient.md).
