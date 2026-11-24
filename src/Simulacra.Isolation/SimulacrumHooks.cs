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

    // Set while CallOriginal runs a hooked method on purpose: the prologue then lets that one call through
    [ThreadStatic]
    private static (object? Instance, int Id) _bypass;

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

    internal static HookedMethod GetOrRewrite(MethodBase method)
    {
        if (_byMethod.TryGetValue(method, out var hooked))
        {
            return hooked;
        }

        if (method.IsAbstract || method.ContainsGenericParameters || method.GetParameters().Any(static p => p.ParameterType.IsByRef))
        {
            throw new ArgumentException($"{method.DeclaringType}.{method.Name} can't be hooked: only non-generic methods with a body and no by-reference parameters can.", nameof(method));
        }

        lock (_rewriteLock)
        {
            if (!_byMethod.TryGetValue(method, out hooked))
            {
                hooked = new HookedMethod(_byId.Count + 1, method);
                ProfilerBridge.Rewrite(method, hooked.Id);
                _byId[hooked.Id] = hooked;
                _byMethod[method] = hooked;
            }

            return hooked;
        }
    }

    // Called from the prologue the profiler puts in front of every hooked method, on every call from any code. Kept
    // cheap: a dictionary lookup and a type check for a call on an instance that isn't a simulacrum
    internal static bool ShouldIntercept(int id, object? instance)
    {
        if (!_byId.TryGetValue(id, out var method))
        {
            return false;
        }

        if (_bypass.Id == id && ReferenceEquals(_bypass.Instance, instance))
        {
            _bypass = default;
            return false;
        }

        return method.FindReplacement(instance) is not null
            || (method.ForSimulacra && instance is not null && FindSimulacrum(instance) is not null);
    }

    internal static object? Intercept(int id, object? instance, object?[] arguments)
    {
        var method = _byId[id];
        var replacements = method.FindReplacements(instance);
        return replacements.Count > 0
            ? Replace(method, instance, replacements, 0, arguments)
            : CallSimulacrum(method, instance, arguments);
    }

    // The replacement at index runs, and can pass the call on to the one registered before it; after the last, a
    // simulacrum's pipeline or the real method runs
    private static object? Replace(HookedMethod method, object? instance, IReadOnlyList<Replacement> replacements, int index, object?[] arguments)
        => index < replacements.Count
            ? replacements[index].Invoke(instance, arguments, next => Replace(method, instance, replacements, index + 1, next))
            : method.ForSimulacra && instance is not null && FindSimulacrum(instance) is not null
                ? CallSimulacrum(method, instance, arguments)
                : CallOriginal(instance, method, arguments);

    private static object? CallSimulacrum(HookedMethod method, object? instance, object?[] arguments)
    {
        var (simulacrum, pipeline) = FindSimulacrum(instance!) ?? throw new InvalidOperationException($"{method.Method.Name} was intercepted, but its instance is no longer a simulacrum.");
        var invocation = new MethodInvocation(simulacrum, (MethodInfo)method.Method, arguments, (_, originalArguments) => CallOriginal(instance!, method, originalArguments));
        return pipeline.Execute(invocation).ReturnValue;
    }

    // Runs the hooked method itself, with the prologue letting this one call through. Its exception is thrown as it is
    private static object? CallOriginal(object? instance, HookedMethod method, object?[] arguments)
    {
        _bypass = (instance, method.Id);
        try
        {
            return method.Method.Invoke(instance, arguments);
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

    // A class derived from the mocked one carries its pipeline; an instance of a sealed class was registered with one.
    // A derived simulacrum's pipeline is in place before its base constructor runs, so calls from there go through it
    private static (ISimulacrum Simulacrum, BehaviorPipeline Pipeline)? FindSimulacrum(object instance)
    {
        if (instance is ISimulacrum simulacrum)
        {
            return (simulacrum, new BehaviorPipeline(simulacrum.Behaviors));
        }

        return _instances.TryGetValue(instance, out var hooked) ? (hooked, hooked.Pipeline) : null;
    }

    /// <summary>
    /// A rewritten method: whether generated simulacra hook it, and its replacements: static mocks, and the spike's
    /// replacements for constructors.
    /// </summary>
    internal sealed class HookedMethod(int id, MethodBase method)
    {
        private ImmutableList<Replacement> _replacements = [];

        public int Id { get; } = id;

        public MethodBase Method { get; } = method;

        public bool ForSimulacra { get; set; }

        public Replacement? FindReplacement(object? instance)
        {
            var replacements = _replacements;

            // The latest replacement wins
            for (var i = replacements.Count - 1; i >= 0; i--)
            {
                if (replacements[i].Matches(instance))
                {
                    return replacements[i];
                }
            }

            return null;
        }

        /// <summary>
        /// The replacements that apply to a call on <paramref name="instance"/>, or in the current flow, latest first.
        /// </summary>
        public IReadOnlyList<Replacement> FindReplacements(object? instance)
        {
            var replacements = _replacements;
            List<Replacement>? matching = null;
            for (var i = replacements.Count - 1; i >= 0; i--)
            {
                if (replacements[i].Matches(instance))
                {
                    (matching ??= []).Add(replacements[i]);
                }
            }

            return matching ?? (IReadOnlyList<Replacement>)[];
        }

        public void Add(Replacement replacement) => ImmutableInterlocked.Update(ref _replacements, static (list, item) => list.Add(item), replacement);

        public void Remove(Replacement replacement) => ImmutableInterlocked.Update(ref _replacements, static (list, item) => list.Remove(item), replacement);
    }

    /// <summary>
    /// Runs instead of a hooked method, for one instance or in one scope (a test, or an async flow). <see cref="Invoke"/> gets the instance,
    /// the arguments, and a function that passes the call on to the replacement before it, or to the real method.
    /// </summary>
    internal sealed record Replacement(object? Instance, InterceptionScope? Scope, Func<object?, object?[], Func<object?[], object?>, object?> Invoke)
    {
        public bool Matches(object? instance) => Scope is not null ? Scope.IsActive : ReferenceEquals(Instance, instance);
    }

    /// <summary>
    /// Stands for an instance of a sealed class in its invocations, and holds its pipeline.
    /// </summary>
    private sealed class HookedInstance(BehaviorPipeline pipeline) : ISimulacrum
    {
        public BehaviorPipeline Pipeline { get; } = pipeline;

        public IList<ISimulacrumBehavior> Behaviors => Pipeline.Behaviors;
    }
}
