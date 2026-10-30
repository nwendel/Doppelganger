namespace Doppelganger;

/// <summary>
/// An indexer that can be set, with its keys. <see cref="Set"/> sets up or verifies its setter.
/// </summary>
/// <typeparam name="TValue">The type of the indexer's value.</typeparam>
/// <typeparam name="TSetAction">A delegate that takes the keys and the value.</typeparam>
public interface IIndexerSetter<TValue, TSetAction> : IFluentInterface
    where TSetAction : Delegate
{
    IVoidSetup<TSetAction> Set(Arg<TValue> value);
}
