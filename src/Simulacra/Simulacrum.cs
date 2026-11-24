using System.Collections.Concurrent;

namespace Simulacra;

/// <summary>
/// Creates simulacra. Every simulacrum is generated at compile time; nothing is emitted at runtime.
/// </summary>
public static class Simulacrum
{
    private static readonly ConcurrentDictionary<TypeSetKey, Func<SimulacrumConstructor?, IEnumerable<ISimulacrumBehavior>, object>> _factories = new();

    /// <summary>
    /// Creates a simulacrum of the interface <typeparamref name="T"/>, or of the delegate type <typeparamref name="T"/>:
    /// a delegate whose calls go through the pipeline as calls of its <c>Invoke</c> method. A class is created with
    /// <see cref="Create{T}(SimulacrumConstructor, IEnumerable{ISimulacrumBehavior})"/>, which names its constructor,
    /// or with the isolation package, with this method too: the profiler routes every member a caller can reach into
    /// the pipeline, so the class is created without running any of its constructors or field initializers.
    /// </summary>
    [SimulacrumGenerator]
    public static T Create<T>(params IEnumerable<ISimulacrumBehavior> behaviors)
        where T : class
        => Create([typeof(T)], null, behaviors) switch
        {
            T simulacrum => simulacrum,
            var simulacrum => (T)(object)Delegate.CreateDelegate(typeof(T), simulacrum, "Invoke"),
        };

    /// <summary>
    /// Creates a simulacrum of the class <typeparamref name="T"/>: a class derived from it, whose overridable members go
    /// through the pipeline, created with the base constructor and arguments <paramref name="constructor"/> names. The
    /// pipeline is in place before the base constructor runs, so the virtual calls it makes go through it too. With the
    /// isolation profiler, non-overridable members go through the pipeline too, and a sealed class is created as itself.
    /// </summary>
    [SimulacrumGenerator(ConstructorArguments = true)]
    public static T Create<T>(SimulacrumConstructor constructor, params IEnumerable<ISimulacrumBehavior> behaviors)
        where T : class
    {
        ArgumentNullException.ThrowIfNull(constructor);
        return (T)Create([typeof(T)], constructor, behaviors);
    }

    [SimulacrumGenerator]
    public static T Create<T, T2>(params IEnumerable<ISimulacrumBehavior> behaviors)
        where T : class
        where T2 : class
        => (T)Create([typeof(T), typeof(T2)], behaviors);

    [SimulacrumGenerator]
    public static T Create<T, T2, T3>(params IEnumerable<ISimulacrumBehavior> behaviors)
        where T : class
        where T2 : class
        where T3 : class
        => (T)Create([typeof(T), typeof(T2), typeof(T3)], behaviors);

    /// <summary>
    /// Creates a simulacrum that implements all of <paramref name="interfaces"/>. The set must have been seen by the
    /// source generator through a call to a <see cref="SimulacrumGeneratorAttribute"/> method. For a single delegate
    /// type, the simulacrum has a public <c>Invoke</c> method with the delegate's signature.
    /// </summary>
    public static ISimulacrum Create(IEnumerable<Type> interfaces, IEnumerable<ISimulacrumBehavior> behaviors)
        => (ISimulacrum)Create(interfaces, null, behaviors);

    /// <summary>
    /// Called by generated code to register the factory for a simulacrum of interfaces or of a delegate type.
    /// </summary>
    [System.ComponentModel.EditorBrowsable(System.ComponentModel.EditorBrowsableState.Never)]
    public static void Register(Type[] interfaces, Func<IEnumerable<ISimulacrumBehavior>, ISimulacrum> factory)
    {
        ArgumentNullException.ThrowIfNull(interfaces);
        ArgumentNullException.ThrowIfNull(factory);

        _factories.TryAdd(TypeSetKey.Create(interfaces), (constructor, behaviors) => constructor is null
            ? factory(behaviors)
            : throw new SimulacrumException($"{TypeSetKey.Create(interfaces)} has no constructors, so it is simulated without constructor arguments."));
    }

    /// <summary>
    /// Called by generated code to register the factory for a simulacrum of a class, which takes the constructor to run.
    /// It returns the simulacrum: a class derived from the class. With the isolation package, generated code registers
    /// its factories with <see cref="RegisterIsolated"/> instead.
    /// </summary>
    [System.ComponentModel.EditorBrowsable(System.ComponentModel.EditorBrowsableState.Never)]
    public static void Register(Type[] types, Func<SimulacrumConstructor, IEnumerable<ISimulacrumBehavior>, object> factory)
    {
        ArgumentNullException.ThrowIfNull(types);
        ArgumentNullException.ThrowIfNull(factory);

        _factories.TryAdd(TypeSetKey.Create(types), (constructor, behaviors) => constructor is not null
            ? factory(constructor, behaviors)
            : throw new SimulacrumException($"{TypeSetKey.Create(types)} is a class, so it is created with one of its constructors, its parameterless one included: call Create<T>(SimulacrumConstructor, behaviors)."));
    }

    /// <summary>
    /// Called by generated code to register the factory for a simulacrum of a class when the isolation package is
    /// referenced. The factory takes the constructor to run, or null to create the simulacrum without running one. It
    /// returns the simulacrum: a class derived from the class, or for a sealed class, an instance of the class itself.
    /// </summary>
    [System.ComponentModel.EditorBrowsable(System.ComponentModel.EditorBrowsableState.Never)]
    public static void RegisterIsolated(Type[] types, Func<SimulacrumConstructor?, IEnumerable<ISimulacrumBehavior>, object> factory)
    {
        ArgumentNullException.ThrowIfNull(types);
        ArgumentNullException.ThrowIfNull(factory);

        _factories.TryAdd(TypeSetKey.Create(types), factory);
    }

    private static object Create(IEnumerable<Type> types, SimulacrumConstructor? constructor, IEnumerable<ISimulacrumBehavior> behaviors)
    {
        ArgumentNullException.ThrowIfNull(types);
        ArgumentNullException.ThrowIfNull(behaviors);

        var key = TypeSetKey.Create(types);
        if (_factories.TryGetValue(key, out var factory))
        {
            return factory(constructor, behaviors);
        }

        throw new SimulacrumException($"No simulacrum was generated for {key}. Simulacra are only generated for interface sets, delegate types and classes passed as type arguments to a [SimulacrumGenerator] method.");
    }

    private sealed class TypeSetKey : IEquatable<TypeSetKey>
    {
        private readonly Type[] _types;

        private TypeSetKey(Type[] types) => _types = types;

        public static TypeSetKey Create(IEnumerable<Type> types)
        {
            var set = types.Distinct().ToArray();
            if (set.Length == 0)
            {
                throw new ArgumentException("At least one interface type must be provided", nameof(types));
            }

            // A delegate type or a class is simulated on its own; anything else must be a set of interfaces. Whether a
            // sealed class can be is the generator's to check: only the isolation profiler can hook it
            if (set is not [{ IsClass: true }] && set.FirstOrDefault(static t => !t.IsInterface) is { } notInterface)
            {
                throw new ArgumentException($"{notInterface.FullName} is not an interface, or a delegate type or class on its own", nameof(types));
            }

            Array.Sort(set, static (x, y) => string.CompareOrdinal(x.AssemblyQualifiedName, y.AssemblyQualifiedName));
            return new TypeSetKey(set);
        }

        public bool Equals(TypeSetKey? other) => other is not null && _types.AsSpan().SequenceEqual(other._types);

        public override bool Equals(object? obj) => Equals(obj as TypeSetKey);

        public override int GetHashCode()
        {
            var hash = default(HashCode);
            foreach (var type in _types)
            {
                hash.Add(type);
            }

            return hash.ToHashCode();
        }

        public override string ToString() => string.Join(" + ", _types.Select(static t => t.FullName));
    }
}
