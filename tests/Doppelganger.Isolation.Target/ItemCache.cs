using System.Diagnostics.CodeAnalysis;

namespace Doppelganger.Isolation.Target;

/// <summary>
/// A sealed generic dependency. All its instantiations share one set of methods, and reference type arguments one
/// compiled body, so a mock of one instantiation must leave the others alone.
/// </summary>
public sealed class ItemCache<T>
{
    private readonly string _name;

    public ItemCache(string name)
    {
        _name = name;
    }

    public int Count => throw new InvalidOperationException($"Can't count {_name}");

    public T Get(string key) => throw new InvalidOperationException($"No {key} in {_name}");

    public bool TryGet(string key, [MaybeNullWhen(false)] out T value) => throw new InvalidOperationException($"No {key} in {_name}");

    public void Put(string key, T value) => throw new InvalidOperationException($"Can't put {key} = {value} in {_name}");

    public TResult Convert<TResult>(string key) => throw new InvalidOperationException($"Can't convert {key} in {_name} to {typeof(TResult).Name}");
}
