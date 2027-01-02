using System.Collections.Concurrent;
using System.Collections.Immutable;
using System.ComponentModel;
using System.Reflection;
using System.Runtime.CompilerServices;
using System.Runtime.ExceptionServices;

namespace Simulacra.Isolation;

/// <summary>
/// Routes calls of class members a simulacrum can't override into its pipeline. Generated simulacra hook the members
/// when they are first created; the profiler then puts a prologue in front of each, which calls back here on every
/// call. A call on a simulacrum (a class derived from the mocked one, or an instance of a sealed class created by its
/// factory) becomes an <see cref="IMethodInvocation"/> run through that simulacrum's pipeline; a call on any other
/// instance runs the real method.
/// </summary>
/// <remarks>
/// The Simulacra and Doppelganger generators look for this type to tell whether the isolation package is referenced.
/// </remarks>
[EditorBrowsable(EditorBrowsableState.Never)]
public static class SimulacrumHooks
{
    private static readonly ConcurrentDictionary<MethodBase, HookedMethod> _byMethod = new();
    private static readonly ConcurrentDictionary<int, HookedMethod> _byId = new();
    private static readonly ConditionalWeakTable<object, HookedInstance> _instances = [];
    private static readonly Lock _rewriteLock = new();

    // Set while CallOriginal runs, so the prologue lets that one call through
    [ThreadStatic]
    private static (object? Instance, int Id) _bypass;

    // Set by the marker the profiler puts in front of a call in marked code (see MarkedCode), right before the call of
    // the hooked method with this id, or with the id negated in observed code; consumed by its prologue
    [ThreadStatic]
    private static int _markedCall;

    // The id ShouldIntercept consumed a marker for, until Intercept runs for it. Negated for a call from observed code
    // that only Intercept can decide on, as it knows which instantiation of a generic type was called.
    [ThreadStatic]
    private static int _interceptingMarkedCall;

    // The arguments of the call Intercept just answered, until the prologue has assigned the last by-reference one
    [ThreadStatic]
    private static (object?[]? Arguments, int Last) _outputs;

    /// <summary>
    /// Called by generated simulacra: makes the profiler rewrite <paramref name="methods"/>, once each, so their calls
    /// on simulacra go through the pipeline.
    /// </summary>
    public static void Hook(MethodInfo[] methods)
    {
        ArgumentNullException.ThrowIfNull(methods);

        foreach (var method in methods)
        {
            GetOrRewrite(method).ForSimulacra = true;
        }

        // A rewrite the runtime refused leaves the simulacrum running the real members, unnoticed
        if (ProfilerBridge.Failure is { } failure)
        {
            throw new IsolationException(failure);
        }
    }

    /// <summary>
    /// Called by the generated factory of a sealed class: makes calls of hooked members on <paramref name="instance"/>,
    /// an instance of the class, go through <paramref name="pipeline"/>. Returns the simulacrum that stands for it in
    /// invocations.
    /// </summary>
    public static ISimulacrum Register(object instance, BehaviorPipeline pipeline)
    {
        ArgumentNullException.ThrowIfNull(instance);
        ArgumentNullException.ThrowIfNull(pipeline);

        var hooked = new HookedInstance(pipeline);
        _instances.AddOrUpdate(instance, hooked);
        return hooked;
    }

    /// <summary>
    /// Called by the generated factory of a sealed class: creates an instance without running a constructor and
    /// registers it with <paramref name="pipeline"/>, then runs <paramref name="constructor"/> on it. The calls the
    /// constructor makes on the instance's hooked members then go through the pipeline too, as they do for a derived
    /// simulacrum. An exception from the constructor is thrown as it is, not wrapped.
    /// </summary>
    public static object Construct(ConstructorInfo constructor, object?[] arguments, BehaviorPipeline pipeline)
    {
        ArgumentNullException.ThrowIfNull(constructor);
        ArgumentNullException.ThrowIfNull(arguments);
        ArgumentNullException.ThrowIfNull(pipeline);

        var instance = RuntimeHelpers.GetUninitializedObject(constructor.DeclaringType!);
        Register(instance, pipeline);
        try
        {
            // Invoking a constructor on an existing object initializes it in place, field initializers included
            constructor.Invoke(instance, arguments);
        }
        catch (TargetInvocationException exception) when (exception.InnerException is not null)
        {
            _instances.Remove(instance);
            ExceptionDispatchInfo.Throw(exception.InnerException);
        }

        return instance;
    }

    /// <summary>
    /// Called by the generated factory of a sealed class: creates an instance of <paramref name="type"/> without running
    /// a constructor or its field initializers, and registers it with <paramref name="pipeline"/>. Every member a caller
    /// can reach that the profiler hooks goes through the pipeline, so its fields are never read by them.
    /// </summary>
    public static object CreateUninitialized(Type type, BehaviorPipeline pipeline)
    {
        ArgumentNullException.ThrowIfNull(type);
        ArgumentNullException.ThrowIfNull(pipeline);

        var instance = RuntimeHelpers.GetUninitializedObject(type);
        Register(instance, pipeline);
        return instance;
    }

    /// <summary>
    /// Called by generated code in a module initializer: hooks the members of a simulacrum's class before any code runs,
    /// as <see cref="Hook"/> does later, since code Hot Reload can edit can only be rewritten before it first runs. Never
    /// throws: what goes wrong here is reported when the simulacrum is created.
    /// </summary>
    public static void Prepare(Func<MethodInfo[]> methods)
    {
        ArgumentNullException.ThrowIfNull(methods);

        try
        {
            foreach (var method in methods())
            {
                GetOrRewrite(method).ForSimulacra = true;
            }
        }
#pragma warning disable CA1031 // A module initializer must not throw; Hook reports the same failure
        catch (Exception)
#pragma warning restore CA1031
        {
        }
    }

    /// <summary>
    /// Called by generated code in a module initializer, for a method that carries attributes marked
    /// <see cref="SimulacrumGeneratorAttribute"/>: makes its calls, from then on, run through its instances of
    /// <paramref name="attributeTypes"/>, in that order, then the method itself. Throws an
    /// <see cref="IsolationException"/> naming the method and its attributes when the profiler can't intercept, such as
    /// when it isn't loaded, rather than leave the method running without them.
    /// </summary>
    public static void Intercept(MethodInfo method, Type[] attributeTypes)
    {
        ArgumentNullException.ThrowIfNull(method);
        ArgumentNullException.ThrowIfNull(attributeTypes);

        InterceptedMethod.Intercept(method, attributeTypes);
    }

    // A member of a generic type is given as the member of any of its instantiations, or of its definition
    internal static HookedMethod GetOrRewrite(MethodBase method)
    {
        method = GetDefinition(method);
        if (_byMethod.TryGetValue(method, out var hooked))
        {
            return hooked;
        }

        // A generic method definition, or a member of a generic type, is rewritten once for all its instantiations; their
        // prologue passes the type arguments of the one that was called
        var parameters = method.GetParameters();
        if (method.IsAbstract || method is MethodInfo { IsGenericMethod: true, IsGenericMethodDefinition: false, ContainsGenericParameters: true } || parameters.Skip(64).Any(static p => p.ParameterType.IsByRef) || parameters.Any(static p => !IsBoxable(p.ParameterType)))
        {
            throw new ArgumentException($"{method.DeclaringType}.{method.Name} can't be hooked: only methods with a body can, whose arguments can be boxed, generic ones only as their definition.", nameof(method));
        }

        lock (_rewriteLock)
        {
            if (!_byMethod.TryGetValue(method, out hooked))
            {
                hooked = new HookedMethod(_byId.Count + 1, method);
                ProfilerBridge.Rewrite(method, hooked.Id, hooked.Outputs, hooked.TypeArgumentCount);
                _byId[hooked.Id] = hooked;
                _byMethod[method] = hooked;
            }

            return hooked;
        }
    }

    // The member as declared on its generic type definition, which all instantiations share; otherwise method itself
    internal static MethodBase GetDefinition(MethodBase method)
        => method.DeclaringType is { IsConstructedGenericType: true } ? method.Module.ResolveMethod(method.MetadataToken)! : method;

    // Called by the marker in front of a call in marked code, with the id negated in observed code
    internal static void MarkCall(int id) => _markedCall = id;

    // Called on every call to every hooked method, so keep it cheap
    internal static bool ShouldIntercept(int id, object? instance)
    {
        // A marker for another id is left alone: that method's call is still to come (its static constructor may be
        // what is running now)
        var marked = _markedCall == id;
        var observed = _markedCall == -id;
        if (marked || observed)
        {
            _markedCall = 0;
        }

        _interceptingMarkedCall = marked ? id : 0;

        if (!_byId.TryGetValue(id, out var method))
        {
            return false;
        }

        // The replacement that would have handled it is told, and decides whether it counts as marked after all. For a
        // generic type, only Intercept knows which instantiation was called, and so which replacement that is.
        var deferred = false;
        if (observed && method.FindReplacement(instance, true, null) is { } observing)
        {
            if (method.TypeArgumentCount > 0)
            {
                deferred = true;
            }
            else if (observing.ObservedCall is { } observedCall && observedCall(instance))
            {
                marked = true;
                _interceptingMarkedCall = id;
            }
        }

        if (_bypass.Id == id && ReferenceEquals(_bypass.Instance, instance))
        {
            _bypass = default;
            return false;
        }

        if (deferred)
        {
            _interceptingMarkedCall = -id;
            return true;
        }

        // For a generic type this may be a replacement for another instantiation: Intercept then runs the real method
        return method.FindReplacement(instance, marked, null) is not null || IsSimulacrum(method, instance);
    }

    // The profiler applies the same rule to the signature
    internal static bool PassesFirstArgument(MethodBase method)
        => method.IsStatic && method.GetParameters() is [{ ParameterType: var type }, ..]
            && type is { IsValueType: false, IsGenericParameter: false, IsByRef: false, IsPointer: false, IsFunctionPointer: false };

    // By-reference arguments come as the values they point to. What is left in their place in arguments when the call
    // has been answered is assigned to the ref and out ones.
    internal static object? Intercept(int id, object? instance, object?[] arguments)
    {
        var method = _byId[id];
        return Intercept(method, method.Method, instance, arguments);
    }

    // Called instead of Intercept by the prologue of a generic method or a method of a generic type, with the type
    // arguments of the instantiation that was called, the type's first: exact ones, also where reference types share
    // the method's code
    internal static object? InterceptGeneric(int id, object? instance, object?[] arguments, RuntimeTypeHandle[] typeArguments)
    {
        var method = _byId[id];
        return Intercept(method, method.Instantiate(typeArguments), instance, arguments);
    }

    // called is the hooked method, or for a generic definition the instantiation that was called
    private static object? Intercept(HookedMethod method, MethodBase called, object? instance, object?[] arguments)
    {
        var marked = _interceptingMarkedCall == method.Id
            || (_interceptingMarkedCall == -method.Id && method.FindReplacement(instance, true, called)?.ObservedCall is { } observedCall && observedCall(instance));
        _interceptingMarkedCall = 0;
        var replacements = method.FindReplacements(instance, marked, called);
        var result = replacements.Length > 0
            ? Replace(method, called, instance, replacements, 0, arguments)
            : IsSimulacrum(method, instance)
                ? CallSimulacrum(method, called, instance, arguments)
                : CallOriginal(instance, method, called, arguments);

        if (method.Outputs != 0)
        {
            HookedMethod.CompleteOutputs(called, method.Outputs, arguments);
            _outputs = (arguments, method.LastOutput);
        }

        return result;
    }

    // Called by the prologue after Intercept, once for each ref or out argument, in order
    internal static object? GetOutput(int index)
    {
        var (arguments, last) = _outputs;
        if (index == last)
        {
            _outputs = default;
        }

        return arguments![index];
    }

    // By value, or by reference to a value
    private static bool IsBoxable(Type type)
    {
        type = type.IsByRef ? type.GetElementType()! : type;
        return type is { IsByRef: false, IsByRefLike: false, IsPointer: false, IsFunctionPointer: false };
    }

    // Each replacement can pass on to the one before it; after the last, the simulacrum's pipeline or the real method
    // runs
    private static object? Replace(HookedMethod method, MethodBase called, object? instance, ImmutableArray<Replacement> replacements, int index, object?[] arguments)
        => index < replacements.Length
            ? replacements[index].Invoke(instance, called, arguments, PassOn(method, called, instance, replacements, index + 1))
            : IsSimulacrum(method, instance)
                ? CallSimulacrum(method, called, instance, arguments)
                : CallOriginal(instance, method, called, arguments);

    // Apart from Replace, as its closure would be made on every call of it, the last one too
    private static Func<object?[], object?> PassOn(HookedMethod method, MethodBase called, object? instance, ImmutableArray<Replacement> replacements, int index)
        => arguments => Replace(method, called, instance, replacements, index, arguments);

    private static bool IsSimulacrum(HookedMethod method, object? instance)
        => method.ForSimulacra && !method.Method.IsStatic && instance is not null && FindSimulacrum(instance) is not null;

    // A generic method's invocation is of the instantiation that was called, so setups match by type argument
    private static object? CallSimulacrum(HookedMethod method, MethodBase called, object? instance, object?[] arguments)
    {
        var (simulacrum, pipeline) = FindSimulacrum(instance!) ?? throw new InvalidOperationException($"{method.Method.Name} was intercepted, but its instance is no longer a simulacrum.");
        if (method.Outputs == 0)
        {
            return pipeline.Execute(new MethodInvocation(simulacrum, (MethodInfo)called, arguments, (_, originalArguments) => CallOriginal(instance!, method, called, originalArguments))).ReturnValue;
        }

        // The invocation keeps the values the call was made with
        var invocation = new MethodInvocation(simulacrum, (MethodInfo)called, (object?[])arguments.Clone(), (_, originalArguments) => CallOriginal(instance!, method, called, originalArguments));
        var result = pipeline.Execute(invocation);
        for (var i = 0; i < arguments.Length; i++)
        {
            arguments[i] = result.Arguments[i];
        }

        return result.ReturnValue;
    }

    // The prologue lets this one call through. A static's prologue passes the first argument, which the call may have
    // changed.
    private static object? CallOriginal(object? instance, HookedMethod method, MethodBase called, object?[] arguments)
    {
        _bypass = (method.PassesFirstArgument ? arguments[0] : instance, method.Id);
        try
        {
            return called.Invoke(instance, arguments);
        }
        catch (TargetInvocationException exception) when (exception.InnerException is not null)
        {
            ExceptionDispatchInfo.Throw(exception.InnerException);
            throw;
        }
        finally
        {
            _bypass = default;
        }
    }

    // A derived simulacrum's pipeline is set before its base constructor runs, so calls from there go through it.
    // Sealed class instances are registered with one.
    private static (ISimulacrum Simulacrum, BehaviorPipeline Pipeline)? FindSimulacrum(object instance)
    {
        if (instance is ISimulacrum simulacrum)
        {
            return (simulacrum, new BehaviorPipeline(simulacrum.Behaviors));
        }

        return _instances.TryGetValue(instance, out var hooked) ? (hooked, hooked.Pipeline) : null;
    }

    internal sealed class HookedMethod(int id, MethodBase method)
    {
        // Latest first
        private ImmutableArray<Replacement> _replacements = [];

        public int Id { get; } = id;

        public MethodBase Method { get; } = method;

        public bool ForSimulacra { get; set; }

        public bool PassesFirstArgument { get; } = SimulacrumHooks.PassesFirstArgument(method);

        // Of the generic type definition the method is declared on, those of the types it is nested in included
        public int TypeArgumentCount { get; } = method.DeclaringType is { IsGenericTypeDefinition: true } type ? type.GetGenericArguments().Length : 0;

        // A bit for each ref or out parameter, by position: those the prologue assigns after the call. Not in and
        // ref readonly ones, which the caller may have given a location that can't be written.
        public long Outputs { get; } = GetOutputs(method);

        public int LastOutput => 63 - (int)long.LeadingZeroCount(Outputs);

        // The prologue unboxes what it assigns, so a value type needs a value. A generic definition's types are those of
        // the instantiation that was called.
        public static void CompleteOutputs(MethodBase called, long outputs, object?[] arguments)
        {
            var parameters = called.GetParameters();
            for (var i = 0; i < arguments.Length && i < 64; i++)
            {
                if ((outputs & (1L << i)) != 0 && arguments[i] is null
                    && parameters[i].ParameterType.GetElementType() is { IsValueType: true, IsGenericParameter: false } type
                    && Nullable.GetUnderlyingType(type) is null)
                {
                    arguments[i] = RuntimeHelpers.GetUninitializedObject(type);
                }
            }
        }

        private static long GetOutputs(MethodBase method)
        {
            var outputs = 0L;
            var parameters = method.GetParameters();
            for (var i = 0; i < parameters.Length && i < 64; i++)
            {
                var parameter = parameters[i];
                if (parameter.ParameterType.IsByRef
                    && (parameter.IsOut || !parameter.IsIn)
                    && !parameter.GetCustomAttributesData().Any(static a => a.AttributeType.FullName is "System.Runtime.CompilerServices.RequiresLocationAttribute" or "System.Runtime.CompilerServices.IsReadOnlyAttribute"))
                {
                    outputs |= 1L << i;
                }
            }

            return outputs;
        }

        // The instantiation of a generic definition that a call was made with: the type's type arguments first, then the
        // method's
        public MethodBase Instantiate(RuntimeTypeHandle[] typeArguments)
        {
            var types = new Type[typeArguments.Length];
            for (var i = 0; i < types.Length; i++)
            {
                types[i] = Type.GetTypeFromHandle(typeArguments[i])!;
            }

            var method = TypeArgumentCount == 0
                ? Method
                : MethodBase.GetMethodFromHandle(Method.MethodHandle, Method.DeclaringType!.MakeGenericType(types[..TypeArgumentCount]).TypeHandle)!;

            return method is MethodInfo { IsGenericMethodDefinition: true } generic
                ? generic.MakeGenericMethod(types[TypeArgumentCount..])
                : method;
        }

        // called is null while the instantiation of a generic type isn't known yet
        public Replacement? FindReplacement(object? instance, bool markedCall, MethodBase? called)
        {
            foreach (var replacement in _replacements)
            {
                if (replacement.Matches(instance, markedCall, called))
                {
                    return replacement;
                }
            }

            return null;
        }

        // Latest first. Usually all of them match, which needs no new list.
        public ImmutableArray<Replacement> FindReplacements(object? instance, bool markedCall, MethodBase called)
        {
            var replacements = _replacements;
            ImmutableArray<Replacement>.Builder? matching = null;
            for (var i = 0; i < replacements.Length; i++)
            {
                if (replacements[i].Matches(instance, markedCall, called))
                {
                    matching?.Add(replacements[i]);
                }
                else if (matching is null)
                {
                    matching = ImmutableArray.CreateBuilder<Replacement>();
                    matching.AddRange(replacements, i);
                }
            }

            return matching?.ToImmutable() ?? replacements;
        }

        public void Add(Replacement replacement) => ImmutableInterlocked.Update(ref _replacements, static (list, item) => list.Insert(0, item), replacement);

        public void Remove(Replacement replacement) => ImmutableInterlocked.Update(ref _replacements, static (list, item) => list.Remove(item), replacement);
    }

    // Applies to one instance, to whatever Filter accepts, or to every call; and while IsActive returns true. Invoke is
    // given the instance, the method that was called (for a generic definition, the instantiation), the arguments, and
    // what to pass the call on to.
    internal sealed record Replacement(object? Instance, Func<bool>? IsActive, Func<object?, MethodBase, object?[], Func<object?[], object?>, object?> Invoke)
    {
        public Func<object, bool>? Filter { get; init; }

        // For a member of a generic type: the one instantiation it applies to
        public Type? DeclaringType { get; init; }

        // Only for calls made from marked code, which the profiler marks
        public bool MarkedCallsOnly { get; init; }

        // For a MarkedCallsOnly one, called with the instance for a call from observed code that it would have handled:
        // true handles it like one from marked code, false runs the real code
        public Func<object?, bool>? ObservedCall { get; init; }

        public bool Matches(object? instance, bool markedCall, MethodBase? called)
        {
            if ((MarkedCallsOnly && !markedCall) || (DeclaringType is not null && called is not null && called.DeclaringType != DeclaringType))
            {
                return false;
            }

            if (Filter is not null ? instance is null || !Filter(instance) : Instance is not null && !ReferenceEquals(Instance, instance))
            {
                return false;
            }

            return IsActive?.Invoke() ?? true;
        }
    }

    // Holds a sealed class instance's pipeline
    private sealed class HookedInstance(BehaviorPipeline pipeline) : ISimulacrum
    {
        public BehaviorPipeline Pipeline { get; } = pipeline;

        public IList<ISimulacrumBehavior> Behaviors => Pipeline.Behaviors;
    }
}
