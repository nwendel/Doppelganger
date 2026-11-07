using System.Collections.Concurrent;
using System.Collections.Immutable;
using System.ComponentModel;
using Doppelganger.Matching;
using Doppelganger.Setups;
using static Doppelganger.MockCore;

namespace Doppelganger.Generated;

/// <summary>
/// Called by the generated members of <see cref="IStaticMembers{T}"/>, and by the generated registration of the statics
/// that test code names. Not meant to be used directly.
/// </summary>
/// <remarks>
/// Like <see cref="MockSupport"/>, but the lambda that makes the call has no instance: it calls the static itself,
/// which the mock intercepts and records instead of running.
/// </remarks>
[EditorBrowsable(EditorBrowsableState.Never)]
public static class StaticMockSupport
{
    private static readonly ConcurrentDictionary<Type, ImmutableHashSet<string>> _registered = new();

    /// <summary>
    /// Called by a generated module initializer with the names of the static members of <paramref name="type"/> that
    /// Setup and Verify lambdas in the assembly name. A <see cref="StaticMock{T}"/> records calls to them from its
    /// creation, so <c>Verify</c> sees calls to a member it has no setup for.
    /// </summary>
    public static void Register(Type type, params string[] names)
    {
        ArgumentNullException.ThrowIfNull(type);
        ArgumentNullException.ThrowIfNull(names);
        _registered.AddOrUpdate(type, _ => [.. names], (_, existing) => existing.Union(names));
    }

    public static ISetup<TResult, TFunction, TAction, TThrowFunction> Method<TStatic, TResult, TFunction, TAction, TThrowFunction>(IStaticMembers<TStatic> members, Action call, ResultKind kind, string member, params Slot[] arguments)
        where TFunction : Delegate
        where TAction : Delegate
        where TThrowFunction : Delegate
    {
        var state = Unpack(members, call, member);
        ArgumentNullException.ThrowIfNull(arguments);
        var matchers = ArgumentPairing.Pair(member, arguments);
        return state.Add(new ValueSetup<TResult, TFunction, TAction, TThrowFunction>(() => state.Core.Record(call, CallKind.Call, matchers), null, kind));
    }

    public static IVoidSetup<TAction, TThrowFunction> VoidMethod<TStatic, TAction, TThrowFunction>(IStaticMembers<TStatic> members, Action call, ResultKind kind, string member, params Slot[] arguments)
        where TAction : Delegate
        where TThrowFunction : Delegate
    {
        var state = Unpack(members, call, member);
        ArgumentNullException.ThrowIfNull(arguments);
        var matchers = ArgumentPairing.Pair(member, arguments);
        return state.Add(new VoidSetup<TAction, TThrowFunction>(() => state.Core.Record(call, CallKind.Call, matchers), null, kind));
    }

    public static IPropertySetup<TValue> Property<TStatic, TValue>(IStaticMembers<TStatic> members, Action get, Action set, string member)
    {
        ArgumentNullException.ThrowIfNull(set);
        var state = Unpack(members, get, member);
        return state.Add(new PropertySetup<TValue>(
            member,
            () => state.Core.Record(get, CallKind.Call, []),
            value => state.Core.Record(set, CallKind.Setter, [value])));
    }

    public static ISetup<TValue, Func<TValue>, Action, Func<Exception>> PropertyGetter<TStatic, TValue>(IStaticMembers<TStatic> members, Action get, string member)
    {
        var state = Unpack(members, get, member);
        return state.Add(new ValueSetup<TValue, Func<TValue>, Action, Func<Exception>>(() => state.Core.Record(get, CallKind.Call, []), null, ResultKind.Value));
    }

    public static IPropertySetter<TValue> PropertySetter<TStatic, TValue>(IStaticMembers<TStatic> members, Action set, string member)
    {
        var state = Unpack(members, set, member);
        return state.Add(new PropertySetter<TValue>(member, value => state.Core.Record(set, CallKind.Setter, [value])));
    }

    /// <summary>
    /// The names registered for <paramref name="type"/>.
    /// </summary>
    internal static IEnumerable<string> GetRegistered(Type type) => _registered.TryGetValue(type, out var names) ? names : [];

    // The member is intercepted before anything records a call to it, which would otherwise run the real member
    private static StaticMembers Unpack<TStatic>(IStaticMembers<TStatic> members, Action call, string member)
    {
        ArgumentNullException.ThrowIfNull(members);
        ArgumentNullException.ThrowIfNull(call);
        ArgumentNullException.ThrowIfNull(member);
        var state = (StaticMembers)members;
        state.Intercept(member[(member.LastIndexOf('.') + 1)..]);
        return state;
    }
}
