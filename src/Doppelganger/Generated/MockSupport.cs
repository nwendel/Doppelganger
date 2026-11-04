using System.ComponentModel;
using Doppelganger.Matching;
using Doppelganger.Setups;
using Simulacra;
using static Doppelganger.MockCore;

namespace Doppelganger.Generated;

/// <summary>
/// Called by the generated members of <see cref="IMockedMembers{T}"/>. Not meant to be used directly.
/// </summary>
/// <remarks>
/// Each method takes a lambda that makes the call on the mock with placeholder arguments, which is recorded to find
/// the member, and the member's arguments, which are paired with the matchers <see cref="Arguments"/> made for them.
/// </remarks>
[EditorBrowsable(EditorBrowsableState.Never)]
public static class MockSupport
{
    public static ISetup<TResult, TFunction, TAction, TThrowFunction> Method<TMock, TResult, TFunction, TAction, TThrowFunction>(IMockedMembers<TMock> members, Action<TMock> call, ResultKind kind, string member, params Slot[] arguments)
        where TMock : class
        where TFunction : Delegate
        where TAction : Delegate
        where TThrowFunction : Delegate
    {
        var (state, instance) = Unpack(members);
        ArgumentNullException.ThrowIfNull(arguments);
        var matchers = ArgumentPairing.Pair(member, arguments);
        return state.Add(new ValueSetup<TResult, TFunction, TAction, TThrowFunction>(() => state.Core.Record(() => call(instance), CallKind.Call, matchers), null, kind));
    }

    public static IVoidSetup<TAction, TThrowFunction> VoidMethod<TMock, TAction, TThrowFunction>(IMockedMembers<TMock> members, Action<TMock> call, ResultKind kind, string member, params Slot[] arguments)
        where TMock : class
        where TAction : Delegate
        where TThrowFunction : Delegate
    {
        var (state, instance) = Unpack(members);
        ArgumentNullException.ThrowIfNull(arguments);
        var matchers = ArgumentPairing.Pair(member, arguments);
        return state.Add(new VoidSetup<TAction, TThrowFunction>(() => state.Core.Record(() => call(instance), CallKind.Call, matchers), null, kind));
    }

    public static IPropertySetup<TValue> Property<TMock, TValue>(IMockedMembers<TMock> members, Action<TMock> get, Action<TMock> set, string member)
        where TMock : class
    {
        var (state, instance) = Unpack(members);
        return state.Add(new PropertySetup<TValue>(
            member,
            () => state.Core.Record(() => get(instance), CallKind.Call, []),
            value => state.Core.Record(() => set(instance), CallKind.Setter, [value])));
    }

    public static ISetup<TValue, Func<TValue>, Action, Func<Exception>> PropertyGetter<TMock, TValue>(IMockedMembers<TMock> members, Action<TMock> get)
        where TMock : class
    {
        var (state, instance) = Unpack(members);
        return state.Add(new ValueSetup<TValue, Func<TValue>, Action, Func<Exception>>(() => state.Core.Record(() => get(instance), CallKind.Call, []), null, ResultKind.Value));
    }

    public static IPropertySetter<TValue> PropertySetter<TMock, TValue>(IMockedMembers<TMock> members, Action<TMock> set, string member)
        where TMock : class
    {
        var (state, instance) = Unpack(members);
        return state.Add(new PropertySetter<TValue>(member, value => state.Core.Record(() => set(instance), CallKind.Setter, [value])));
    }

    public static IIndexerSetup<TValue, TGetFunction, TGetAction, TGetThrowFunction, TSetAction, TSetThrowFunction> Indexer<TMock, TValue, TGetFunction, TGetAction, TGetThrowFunction, TSetAction, TSetThrowFunction>(IMockedMembers<TMock> members, Action<TMock> get, Action<TMock> set, string member, params Slot[] keys)
        where TMock : class
        where TGetFunction : Delegate
        where TGetAction : Delegate
        where TGetThrowFunction : Delegate
        where TSetAction : Delegate
        where TSetThrowFunction : Delegate
    {
        var (state, instance) = Unpack(members);
        ArgumentNullException.ThrowIfNull(keys);
        var matchers = ArgumentPairing.Pair(member, keys);
        return state.Add(new IndexerSetup<TValue, TGetFunction, TGetAction, TGetThrowFunction, TSetAction, TSetThrowFunction>(
            member,
            () => state.Core.Record(() => get(instance), CallKind.Call, matchers),
            value => state.Core.Record(() => set(instance), CallKind.Setter, [.. matchers, value])));
    }

    public static ISetup<TValue, TGetFunction, TGetAction, TGetThrowFunction> IndexerGetter<TMock, TValue, TGetFunction, TGetAction, TGetThrowFunction>(IMockedMembers<TMock> members, Action<TMock> get, string member, params Slot[] keys)
        where TMock : class
        where TGetFunction : Delegate
        where TGetAction : Delegate
        where TGetThrowFunction : Delegate
    {
        var (state, instance) = Unpack(members);
        ArgumentNullException.ThrowIfNull(keys);
        var matchers = ArgumentPairing.Pair(member, keys);
        return state.Add(new ValueSetup<TValue, TGetFunction, TGetAction, TGetThrowFunction>(() => state.Core.Record(() => get(instance), CallKind.Call, matchers), null, ResultKind.Value));
    }

    public static IIndexerSetter<TValue, TSetAction, TSetThrowFunction> IndexerSetter<TMock, TValue, TSetAction, TSetThrowFunction>(IMockedMembers<TMock> members, Action<TMock> set, string member, params Slot[] keys)
        where TMock : class
        where TSetAction : Delegate
        where TSetThrowFunction : Delegate
    {
        var (state, instance) = Unpack(members);
        ArgumentNullException.ThrowIfNull(keys);
        var matchers = ArgumentPairing.Pair(member, keys);
        return state.Add(new IndexerSetter<TValue, TSetAction, TSetThrowFunction>(member, value => state.Core.Record(() => set(instance), CallKind.Setter, [.. matchers, value])));
    }

    /// <summary>
    /// Called by a generated <c>New</c> member of a mocked class, with the documentation comment ID of the constructor it
    /// stands for and the arguments, one per parameter.
    /// </summary>
    public static IConstructorCall<TMock> Constructor<TMock>(IMockConstructors<TMock> constructors, string id, object?[] arguments)
        where TMock : class
    {
        ArgumentNullException.ThrowIfNull(constructors);
        return new ConstructorCall<TMock>(new SimulacrumConstructor(id, arguments));
    }

    /// <summary>
    /// Called by a generated interceptor before the setup member call it intercepts, with the positions of the arguments
    /// written as matchers, so they are paired by position rather than by their placeholder values.
    /// </summary>
    public static void MatcherPositions(string positions)
    {
        ArgumentNullException.ThrowIfNull(positions);
        MatcherCapture.SetPositions(positions);
    }

    private static (MockedMembers State, TMock Instance) Unpack<TMock>(IMockedMembers<TMock> members)
        where TMock : class
    {
        ArgumentNullException.ThrowIfNull(members);
        var state = (MockedMembers)members;
        return (state, (TMock)state.Instance);
    }
}

/// <summary>
/// What a generated member returns, so its setup can wrap results in tasks.
/// </summary>
[EditorBrowsable(EditorBrowsableState.Never)]
public enum ResultKind
{
    Value,
    Task,
    ValueTask,
}
