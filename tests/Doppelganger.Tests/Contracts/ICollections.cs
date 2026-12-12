using System.Collections;

namespace Doppelganger.Tests.Contracts;

public interface ICollections
{
    int[] Array();

    IEnumerable<int> Enumerable();

    ICollection<int> Collection();

    IList<int> List();

    IReadOnlyCollection<int> ReadOnlyCollection();

    IReadOnlyList<int> ReadOnlyList();

    ISet<int> Set();

    IReadOnlySet<int> ReadOnlySet();

    IDictionary<string, int> Dictionary();

    IReadOnlyDictionary<string, int> ReadOnlyDictionary();

    IEnumerable NonGenericEnumerable();

    ICollection NonGenericCollection();

    IList NonGenericList();

    [System.Diagnostics.CodeAnalysis.SuppressMessage("Design", "CA1002:Do not expose generic lists", Justification = "The tests cover the default value of a concrete List<T> return type.")]
    List<int> ConcreteList();

    Dictionary<string, int> ConcreteDictionary();

    HashSet<int> ConcreteSet();

    IAsyncEnumerable<int> AsyncEnumerable();

    string Text();

    Task<IReadOnlyList<int>> ReadListAsync();

    ValueTask<IEnumerable<int>> EnumerableValueAsync();

    ValueTask CompletedValueAsync();

    ValueTask<int> NumberValueAsync();

    [System.Diagnostics.CodeAnalysis.SuppressMessage("Design", "CA1002:Do not expose generic lists", Justification = "The tests cover the default value of a concrete List<T> out parameter.")]
    bool TryGetList(out List<int> list);
}
