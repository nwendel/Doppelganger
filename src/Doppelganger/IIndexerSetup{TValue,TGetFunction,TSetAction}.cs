namespace Doppelganger;

/// <summary>
/// An indexer with a getter and a setter, with its keys.
/// </summary>
/// <typeparam name="TValue">The type of the indexer's value.</typeparam>
/// <typeparam name="TGetFunction">A delegate that takes the keys and returns the value.</typeparam>
/// <typeparam name="TSetAction">A delegate that takes the keys and the value.</typeparam>
public interface IIndexerSetup<TValue, TGetFunction, TSetAction> : ISetup<TValue, TGetFunction>, IIndexerSetter<TValue, TSetAction>
    where TGetFunction : Delegate
    where TSetAction : Delegate
{
}
