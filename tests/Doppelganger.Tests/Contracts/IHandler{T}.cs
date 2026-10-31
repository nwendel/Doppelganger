namespace Doppelganger.Tests.Contracts;

public interface IHandler<in T>
{
    bool Handle(T value);
}
