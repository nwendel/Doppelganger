namespace Doppelganger.Tests.Contracts;

public interface IReadRepository<T, in TKey>
    where T : class, IEntity<TKey>
    where TKey : notnull
{
    T? Get(TKey id);

    IReadOnlyList<T> Find(Func<T, bool> predicate);
}
