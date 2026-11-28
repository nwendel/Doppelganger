using System.Collections.Concurrent;
using System.Collections.Immutable;
using System.ComponentModel;
using System.Reflection;
using System.Runtime.CompilerServices;
using System.Runtime.ExceptionServices;
using Doppelganger.Matching;
using Doppelganger.Setups;
using static Doppelganger.MockCore;

namespace Doppelganger.Generated;

/// <summary>
/// Called by the generated setup members of static mocks, those of <see cref="IMockedStatics{T}"/>, of the mock
/// classes generated for static classes and of <see cref="IMockedStaticExtensions{T}"/>, and by the generated registration of
/// the statics and static extension members that test code names. Not meant to be used directly.
/// </summary>
/// <remarks>
/// Like <see cref="MockSupport"/>, but the lambda that makes the call has no instance: it calls the static itself,
/// which the mock intercepts and records instead of running. <c>members</c> is what the Setup or Verify lambda
/// received, or the state a generated mock class's members hold.
/// </remarks>
[EditorBrowsable(EditorBrowsableState.Never)]
public static class StaticMockSupport
{
    private static readonly ConcurrentDictionary<Type, ImmutableHashSet<string>> _registered = new();

    // By the type they're declared for, not their declaring class
    private static readonly ConcurrentDictionary<Type, ImmutableHashSet<MethodInfo>> _extensions = new();

    /// <summary>
    /// Called by a generated module initializer with the names of the static members of <paramref name="type"/> that
    /// Setup and Verify lambdas in the assembly name. A static mock records calls to them from its creation, so
    /// <c>Verify</c> sees calls to a member it has no setup for.
    /// </summary>
    public static void Register(Type type, params string[] names)
    {
        ArgumentNullException.ThrowIfNull(type);
        ArgumentNullException.ThrowIfNull(names);
        _registered.AddOrUpdate(type, _ => [.. names], (_, existing) => existing.Union(names));
    }

    public static ISetup<TResult, TFunction, TAction, TThrowFunction> Method<TResult, TFunction, TAction, TThrowFunction>(object members, Action call, ResultKind kind, string member, params Slot[] arguments)
        where TFunction : Delegate
        where TAction : Delegate
        where TThrowFunction : Delegate
    {
        var state = Unpack(members, call, member);
        ArgumentNullException.ThrowIfNull(arguments);
        var matchers = ArgumentPairing.Pair(member, arguments);
        return state.Add(new ValueSetup<TResult, TFunction, TAction, TThrowFunction>(() => state.Core.Record(call, CallKind.Call, matchers), null, kind));
    }

    public static IVoidSetup<TAction, TThrowFunction> VoidMethod<TAction, TThrowFunction>(object members, Action call, ResultKind kind, string member, params Slot[] arguments)
        where TAction : Delegate
        where TThrowFunction : Delegate
    {
        var state = Unpack(members, call, member);
        ArgumentNullException.ThrowIfNull(arguments);
        var matchers = ArgumentPairing.Pair(member, arguments);
        return state.Add(new VoidSetup<TAction, TThrowFunction>(() => state.Core.Record(call, CallKind.Call, matchers), null, kind));
    }

    public static IPropertySetup<TValue> Property<TValue>(object members, Action get, Action set, string member)
    {
        ArgumentNullException.ThrowIfNull(set);
        var state = Unpack(members, get, member);
        return state.Add(new PropertySetup<TValue>(
            member,
            () => state.Core.Record(get, CallKind.Call, []),
            value => state.Core.Record(set, CallKind.Setter, [value])));
    }

    public static ISetup<TValue, Func<TValue>, Action, Func<Exception>> PropertyGetter<TValue>(object members, Action get, string member)
    {
        var state = Unpack(members, get, member);
        return state.Add(new ValueSetup<TValue, Func<TValue>, Action, Func<Exception>>(() => state.Core.Record(get, CallKind.Call, []), null, ResultKind.Value));
    }

    public static IPropertySetter<TValue> PropertySetter<TValue>(object members, Action set, string member)
    {
        var state = Unpack(members, set, member);
        return state.Add(new PropertySetter<TValue>(member, value => state.Core.Record(set, CallKind.Setter, [value])));
    }

    /// <summary>
    /// Called by a generated module initializer with the static extension members declared for
    /// <paramref name="type"/> that SetupExtension and VerifyExtension lambdas in the assembly name, each a delegate to
    /// its implementation method on the declaring class, such as <c>new Func&lt;DateTime&gt;(Extensions.get_Tomorrow)</c>.
    /// A static mock of <paramref name="type"/> records calls to them from its creation.
    /// </summary>
    public static void RegisterExtensions(Type type, params Delegate[] members)
    {
        ArgumentNullException.ThrowIfNull(type);
        ArgumentNullException.ThrowIfNull(members);
        var methods = members.Select(static m => m.Method).ToArray();
        _extensions.AddOrUpdate(type, _ => [.. methods], (_, existing) => existing.Union(methods));
    }

    /// <summary>
    /// A static extension method, given as a delegate to its implementation, such as
    /// <c>new Func&lt;string, string&gt;(FileExtensions.ReadAllJson)</c>.
    /// </summary>
    public static ISetup<TResult, TFunction, TAction, TThrowFunction> ExtensionMethod<TResult, TFunction, TAction, TThrowFunction>(object members, Delegate extension, ResultKind kind, string member, params Slot[] arguments)
        where TFunction : Delegate
        where TAction : Delegate
        where TThrowFunction : Delegate
    {
        var (state, call) = Prepare(members, extension);
        ArgumentNullException.ThrowIfNull(arguments);
        var matchers = ArgumentPairing.Pair(member, arguments);
        return state.Add(new ValueSetup<TResult, TFunction, TAction, TThrowFunction>(() => state.Core.Record(call, CallKind.Call, matchers), null, kind));
    }

    /// <summary>
    /// A static extension method that returns nothing, given as a delegate to its implementation.
    /// </summary>
    public static IVoidSetup<TAction, TThrowFunction> ExtensionVoidMethod<TAction, TThrowFunction>(object members, Delegate extension, ResultKind kind, string member, params Slot[] arguments)
        where TAction : Delegate
        where TThrowFunction : Delegate
    {
        var (state, call) = Prepare(members, extension);
        ArgumentNullException.ThrowIfNull(arguments);
        var matchers = ArgumentPairing.Pair(member, arguments);
        return state.Add(new VoidSetup<TAction, TThrowFunction>(() => state.Core.Record(call, CallKind.Call, matchers), null, kind));
    }

    /// <summary>
    /// A static extension property with a getter and a setter, given as delegates to their implementations,
    /// <c>get_Name</c> and <c>set_Name</c>.
    /// </summary>
    public static IPropertySetup<TValue> ExtensionProperty<TValue>(object members, Delegate getter, Delegate setter, string member)
    {
        var (state, get) = Prepare(members, getter);
        var (_, set) = Prepare(members, setter);
        return state.Add(new PropertySetup<TValue>(
            member,
            () => state.Core.Record(get, CallKind.Call, []),
            value => state.Core.Record(set, CallKind.Call, [value])));
    }

    /// <summary>
    /// A static extension property with only a getter, given as a delegate to its implementation, <c>get_Name</c>.
    /// </summary>
    public static ISetup<TValue, Func<TValue>, Action, Func<Exception>> ExtensionPropertyGetter<TValue>(object members, Delegate getter)
    {
        var (state, get) = Prepare(members, getter);
        return state.Add(new ValueSetup<TValue, Func<TValue>, Action, Func<Exception>>(() => state.Core.Record(get, CallKind.Call, []), null, ResultKind.Value));
    }

    /// <summary>
    /// A static extension property with only a setter, given as a delegate to its implementation, <c>set_Name</c>.
    /// </summary>
    public static IPropertySetter<TValue> ExtensionPropertySetter<TValue>(object members, Delegate setter, string member)
    {
        var (state, set) = Prepare(members, setter);
        return state.Add(new PropertySetter<TValue>(member, value => state.Core.Record(set, CallKind.Call, [value])));
    }

    internal static IEnumerable<string> GetRegistered(Type type) => _registered.TryGetValue(type, out var names) ? names : [];

    internal static IEnumerable<MethodInfo> GetRegisteredExtensions(Type type) => _extensions.TryGetValue(type, out var methods) ? methods : [];

    // Intercept before recording, or recording would run the real member
    private static StaticMembers Unpack(object members, Action call, string member)
    {
        ArgumentNullException.ThrowIfNull(members);
        ArgumentNullException.ThrowIfNull(call);
        ArgumentNullException.ThrowIfNull(member);
        var state = members as StaticMembers ?? throw new ArgumentException("Not the state of a static mock's Setup or Verify lambda.", nameof(members));
        state.Intercept(member[(member.LastIndexOf('.') + 1)..]);
        return state;
    }

    // Intercepts exactly the implementation method, and calls it with placeholder arguments for the mock to record.
    // A setter's setup is recorded as a call: its declaring class has no property it belongs to.
    private static (StaticMembers State, Action Call) Prepare(object members, Delegate extension)
    {
        ArgumentNullException.ThrowIfNull(members);
        ArgumentNullException.ThrowIfNull(extension);
        var state = members as StaticExtensions ?? throw new ArgumentException("Not the state of a static mock's SetupExtension or VerifyExtension lambda.", nameof(members));
        var method = extension.Method;
        state.Intercept(method);

        var arguments = method.GetParameters().Select(static p => Default(p.ParameterType)).ToArray();
        return (state, () =>
        {
            try
            {
                method.Invoke(null, (object?[])arguments.Clone());
            }
            catch (TargetInvocationException exception) when (exception.InnerException is not null)
            {
                ExceptionDispatchInfo.Throw(exception.InnerException);
            }
        });
    }

    private static object? Default(Type type)
        => type.IsValueType && Nullable.GetUnderlyingType(type) is null ? RuntimeHelpers.GetUninitializedObject(type) : null;
}
