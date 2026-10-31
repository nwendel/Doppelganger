using System.Collections.Concurrent;

namespace Simulacra;

/// <summary>
/// Creates simulacra. Every simulacrum is generated at compile time; nothing is emitted at runtime.
/// </summary>
public static class Simulacrum
{
    private static readonly ConcurrentDictionary<TypeSetKey, Func<IEnumerable<ISimulacrumBehavior>, ISimulacrum>> _factories = new();

    /// <summary>
    /// Creates a simulacrum of the interface <typeparamref name="T"/>, or of the delegate type <typeparamref name="T"/>:
    /// a delegate whose calls go through the pipeline as calls of its <c>Invoke</c> method.
    /// </summary>
    [SimulacrumGenerator]
    public static T Create<T>(params IEnumerable<ISimulacrumBehavior> behaviors)
        where T : class
        => Create([typeof(T)], behaviors) switch
        {
            T simulacrum => simulacrum,
            var simulacrum => (T)(object)Delegate.CreateDelegate(typeof(T), simulacrum, "Invoke"),
        };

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
    {
        ArgumentNullException.ThrowIfNull(interfaces);
        ArgumentNullException.ThrowIfNull(behaviors);

        var key = TypeSetKey.Create(interfaces);
        if (_factories.TryGetValue(key, out var factory))
        {
            return factory(behaviors);
        }

        throw new SimulacrumException($"No simulacrum was generated for {key}. Simulacra are only generated for interface sets and delegate types passed as type arguments to a [SimulacrumGenerator] method.");
    }

    /// <summary>
    /// Called by generated code to register the factory for a simulacrum.
    /// </summary>
    [System.ComponentModel.EditorBrowsable(System.ComponentModel.EditorBrowsableState.Never)]
    public static void Register(Type[] interfaces, Func<IEnumerable<ISimulacrumBehavior>, ISimulacrum> factory)
    {
        ArgumentNullException.ThrowIfNull(interfaces);
        ArgumentNullException.ThrowIfNull(factory);

        _factories.TryAdd(TypeSetKey.Create(interfaces), factory);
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

            // A delegate type is simulated on its own; anything else must be a set of interfaces
            if (!(set is [{ } single] && typeof(Delegate).IsAssignableFrom(single)) && set.FirstOrDefault(static t => !t.IsInterface) is { } notInterface)
            {
                throw new ArgumentException($"{notInterface.FullName} is not an interface or a delegate type", nameof(types));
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
