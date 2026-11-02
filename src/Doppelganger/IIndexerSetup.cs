namespace Doppelganger;

/// <summary>
/// An indexer with a getter and a setter, with its keys. The getter is set up like a method that takes the keys, and
/// <see cref="IIndexerSetter{TValue, TSetAction, TSetThrowFunction}.Set"/> sets up the setter.
/// </summary>
/// <typeparam name="TValue">The type of the indexer's value.</typeparam>
/// <typeparam name="TGetFunction">A delegate that takes the keys and returns the value.</typeparam>
/// <typeparam name="TGetAction">A delegate that takes the keys.</typeparam>
/// <typeparam name="TGetThrowFunction">A delegate that takes the keys and returns an exception.</typeparam>
/// <typeparam name="TSetAction">A delegate that takes the keys and the value.</typeparam>
/// <typeparam name="TSetThrowFunction">A delegate that takes the keys and the value and returns an exception.</typeparam>
public interface IIndexerSetup<TValue, TGetFunction, TGetAction, TGetThrowFunction, TSetAction, TSetThrowFunction>
    : ISetup<TValue, TGetFunction, TGetAction, TGetThrowFunction>, IIndexerSetter<TValue, TSetAction, TSetThrowFunction>
    where TGetFunction : Delegate
    where TGetAction : Delegate
    where TGetThrowFunction : Delegate
    where TSetAction : Delegate
    where TSetThrowFunction : Delegate
{
}
