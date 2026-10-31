using System.Collections;

namespace Simulacra.Tests.Contracts;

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

    List<int> ConcreteList();

    Dictionary<string, int> ConcreteDictionary();

    HashSet<int> ConcreteSet();

    IAsyncEnumerable<int> AsyncEnumerable();

    string Text();

    Task<IReadOnlyList<int>> ListAsync();

    ValueTask<IEnumerable<int>> EnumerableValueAsync();

    ValueTask CompletedValueAsync();

    ValueTask<int> NumberValueAsync();

    bool TryGetList(out List<int> list);
}
