namespace Doppelganger.Tests.Contracts;

public interface IConverter
{
    T Convert<T>(object value);
}
