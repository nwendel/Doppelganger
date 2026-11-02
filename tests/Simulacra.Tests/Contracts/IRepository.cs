namespace Simulacra.Tests.Contracts;

public interface IRepository<T> : IReadRepository<T>
{
    void Add(T item);

    Task SaveAsync(CancellationToken cancellationToken = default);

    Task<int> CountAsync();

    ValueTask<T?> FindAsync(int id);
}
