namespace Simulacra.Tests.Contracts;

public interface IReadRepository<T>
{
    T? Get(int id);

    IReadOnlyList<T> All { get; }
}
