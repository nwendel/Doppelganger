namespace Doppelganger.Tests.Contracts;

public interface IKeyedCalculator<TKey>
{
    int Add(TKey key, int a, int b);

    TResult Pick<TResult>(TKey key, TResult first, TResult second);
}
