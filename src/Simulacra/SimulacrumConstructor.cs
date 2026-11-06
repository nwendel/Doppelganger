using System.ComponentModel;

namespace Simulacra;

/// <summary>
/// Which constructor of a class a simulacrum runs, and its arguments. Made by generated code, which names the
/// constructor by its documentation comment ID, such as <c>M:Shop.Repository.#ctor(System.String)</c>.
/// </summary>
public sealed class SimulacrumConstructor
{
    [EditorBrowsable(EditorBrowsableState.Never)]
    public SimulacrumConstructor(string id, object?[] arguments)
    {
        ArgumentNullException.ThrowIfNull(id);
        ArgumentNullException.ThrowIfNull(arguments);

        Id = id;
        Arguments = arguments;
    }

    /// <summary>
    /// The documentation comment ID of the class's constructor.
    /// </summary>
    public string Id { get; }

    /// <summary>
    /// The arguments, one per parameter of the constructor.
    /// </summary>
    public IReadOnlyList<object?> Arguments { get; }

    public override string ToString() => Id;
}
