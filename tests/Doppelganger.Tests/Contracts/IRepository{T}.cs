namespace Doppelganger.Tests.Contracts;

public interface IRepository<T>
{
    T? Get(int id);

    void Save(T item);
}
