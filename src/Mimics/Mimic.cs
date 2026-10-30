using System.Collections.Concurrent;

namespace Mimics;

/// <summary>
/// Creates mimics. Every mimic is generated at compile time; nothing is emitted at runtime.
/// </summary>
public static class Mimic
{
    private static readonly ConcurrentDictionary<TypeSetKey, Func<IEnumerable<IMimicBehavior>, IMimic>> _factories = new();

    [MimicGenerator]
    public static T Create<T>(params IEnumerable<IMimicBehavior> behaviors)
        where T : class
        => (T)Create([typeof(T)], behaviors);

    [MimicGenerator]
    public static T Create<T, T2>(params IEnumerable<IMimicBehavior> behaviors)
        where T : class
        where T2 : class
        => (T)Create([typeof(T), typeof(T2)], behaviors);

    [MimicGenerator]
    public static T Create<T, T2, T3>(params IEnumerable<IMimicBehavior> behaviors)
        where T : class
        where T2 : class
        where T3 : class
        => (T)Create([typeof(T), typeof(T2), typeof(T3)], behaviors);

    /// <summary>
    /// Creates a mimic that implements all of <paramref name="interfaces"/>. The set must have been seen by the
    /// source generator through a call to a <see cref="MimicGeneratorAttribute"/> method.
    /// </summary>
    public static IMimic Create(IEnumerable<Type> interfaces, IEnumerable<IMimicBehavior> behaviors)
    {
        ArgumentNullException.ThrowIfNull(interfaces);
        ArgumentNullException.ThrowIfNull(behaviors);

        var key = TypeSetKey.Create(interfaces);
        if (_factories.TryGetValue(key, out var factory))
        {
            return factory(behaviors);
        }

        throw new MimicException($"No mimic was generated for {key}. Mimics are only generated for interface sets passed as type arguments to a [MimicGenerator] method.");
    }

    /// <summary>
    /// Called by generated code to register the factory for a mimic.
    /// </summary>
    [System.ComponentModel.EditorBrowsable(System.ComponentModel.EditorBrowsableState.Never)]
    public static void Register(Type[] interfaces, Func<IEnumerable<IMimicBehavior>, IMimic> factory)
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

            if (set.FirstOrDefault(static t => !t.IsInterface) is { } notInterface)
            {
                throw new ArgumentException($"{notInterface.FullName} is not an interface", nameof(types));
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
