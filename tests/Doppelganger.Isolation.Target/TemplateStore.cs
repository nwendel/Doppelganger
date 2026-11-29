using System.Diagnostics.CodeAnalysis;

namespace Doppelganger.Isolation.Target;

/// <summary>
/// A dependency with non-virtual generic methods, which only Doppelganger.Isolation can mock. Reference type arguments
/// share one compiled body, so a mock must still tell them apart.
/// </summary>
public class TemplateStore
{
    private readonly string _connectionString;

    public TemplateStore(string connectionString)
    {
        _connectionString = connectionString;
    }

    public bool Save<T>(T template)
        where T : Template
        => throw new InvalidOperationException($"Can't save {template?.Name} to {_connectionString}");

    public T Load<T>(string name)
        where T : Template
        => throw new InvalidOperationException($"Can't load {name} from {_connectionString}");

    public int Count<T>() => throw new InvalidOperationException($"Can't count {typeof(T).Name} in {_connectionString}");

    public bool TryFind<T>(string name, [MaybeNullWhen(false)] out T template) => throw new InvalidOperationException($"Can't find {name} in {_connectionString}");
}
