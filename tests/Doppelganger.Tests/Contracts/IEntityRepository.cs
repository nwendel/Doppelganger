namespace Doppelganger.Tests.Contracts;

public interface IEntityRepository<T, TKey> : IReadRepository<T, TKey>
    where T : class, IEntity<TKey>
    where TKey : notnull
{
    void Add(T item);
}
