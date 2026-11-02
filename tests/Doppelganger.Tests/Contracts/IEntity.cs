namespace Doppelganger.Tests.Contracts;

public interface IEntity<out TKey>
{
    TKey Id { get; }
}
