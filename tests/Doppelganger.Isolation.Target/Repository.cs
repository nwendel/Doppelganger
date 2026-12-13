namespace Doppelganger.Isolation.Target;

/// <summary>
/// A generic base class with non-virtual members, which a derived class inherits as members of one instantiation.
/// </summary>
public class Repository<T>
    where T : class
{
    private readonly string _table;

    public Repository(string table)
    {
        _table = table;
    }

    public T Find(int id) => throw new InvalidOperationException($"No {id} in {_table}");

    public virtual int Count() => throw new InvalidOperationException($"Can't count {_table}");
}
