using System.ComponentModel;
using Doppelganger.Matching;
using Doppelganger.Setups;
using static Doppelganger.MockCore;

namespace Doppelganger.Generated;

/// <summary>
/// Called by the generated members of <see cref="IMockedMembers{T}"/>. Not meant to be used directly.
/// </summary>
/// <remarks>
/// Each method takes a lambda that makes the call on the mock with placeholder arguments, which is recorded to find
/// the member, and the <see cref="Arg{T}"/> values to match its arguments with.
/// </remarks>
[EditorBrowsable(EditorBrowsableState.Never)]
public static class MockSupport
{
    public static ISetup<TResult, TFunction> Method<TMock, TResult, TFunction>(IMockedMembers<TMock> members, Action<TMock> call, ResultKind kind, params IArgument[] arguments)
        where TMock : class
        where TFunction : Delegate
    {
        var (state, instance) = Unpack(members);
        return state.Add(new ValueSetup<TResult, TFunction>(() => state.Core.Record(() => call(instance), CallKind.Call, Matchers(arguments)), null, kind));
    }

    public static IVoidSetup<TAction> VoidMethod<TMock, TAction>(IMockedMembers<TMock> members, Action<TMock> call, ResultKind kind, params IArgument[] arguments)
        where TMock : class
        where TAction : Delegate
    {
        var (state, instance) = Unpack(members);
        return state.Add(new VoidSetup<TAction>(() => state.Core.Record(() => call(instance), CallKind.Call, Matchers(arguments)), null, kind));
    }

    public static IPropertySetup<TValue> Property<TMock, TValue>(IMockedMembers<TMock> members, Action<TMock> get, Action<TMock> set)
        where TMock : class
    {
        var (state, instance) = Unpack(members);
        return state.Add(new PropertySetup<TValue>(
            () => state.Core.Record(() => get(instance), CallKind.Call, []),
            value => state.Core.Record(() => set(instance), CallKind.Setter, [value])));
    }

    public static ISetup<TValue, Func<TValue>> PropertyGetter<TMock, TValue>(IMockedMembers<TMock> members, Action<TMock> get)
        where TMock : class
    {
        var (state, instance) = Unpack(members);
        return state.Add(new ValueSetup<TValue, Func<TValue>>(() => state.Core.Record(() => get(instance), CallKind.Call, []), null, ResultKind.Value));
    }

    public static IPropertySetter<TValue> PropertySetter<TMock, TValue>(IMockedMembers<TMock> members, Action<TMock> set)
        where TMock : class
    {
        var (state, instance) = Unpack(members);
        return state.Add(new PropertySetter<TValue>(value => state.Core.Record(() => set(instance), CallKind.Setter, [value])));
    }

    public static IIndexerSetup<TValue, TGetFunction, TSetAction> Indexer<TMock, TValue, TGetFunction, TSetAction>(IMockedMembers<TMock> members, Action<TMock> get, Action<TMock> set, params IArgument[] keys)
        where TMock : class
        where TGetFunction : Delegate
        where TSetAction : Delegate
    {
        var (state, instance) = Unpack(members);
        var matchers = Matchers(keys);
        return state.Add(new IndexerSetup<TValue, TGetFunction, TSetAction>(
            () => state.Core.Record(() => get(instance), CallKind.Call, matchers),
            value => state.Core.Record(() => set(instance), CallKind.Setter, [.. matchers, value])));
    }

    public static ISetup<TValue, TGetFunction> IndexerGetter<TMock, TValue, TGetFunction>(IMockedMembers<TMock> members, Action<TMock> get, params IArgument[] keys)
        where TMock : class
        where TGetFunction : Delegate
    {
        var (state, instance) = Unpack(members);
        return state.Add(new ValueSetup<TValue, TGetFunction>(() => state.Core.Record(() => get(instance), CallKind.Call, Matchers(keys)), null, ResultKind.Value));
    }

    public static IIndexerSetter<TValue, TSetAction> IndexerSetter<TMock, TValue, TSetAction>(IMockedMembers<TMock> members, Action<TMock> set, params IArgument[] keys)
        where TMock : class
        where TSetAction : Delegate
    {
        var (state, instance) = Unpack(members);
        var matchers = Matchers(keys);
        return state.Add(new IndexerSetter<TValue, TSetAction>(value => state.Core.Record(() => set(instance), CallKind.Setter, [.. matchers, value])));
    }

    private static (MockedMembers State, TMock Instance) Unpack<TMock>(IMockedMembers<TMock> members)
        where TMock : class
    {
        ArgumentNullException.ThrowIfNull(members);
        var state = (MockedMembers)members;
        return (state, (TMock)state.Instance);
    }

    private static IArgumentMatcher[] Matchers(IArgument[] arguments)
        => [.. arguments.Select(static a => ((IMatcherSource)a).Matcher)];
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
