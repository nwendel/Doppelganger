using Doppelganger.Generated;
using Doppelganger.Matching;

namespace Doppelganger.Setups;

internal sealed class IndexerSetup<TValue, TGetFunction, TGetAction, TGetThrowFunction, TSetAction, TSetThrowFunction>(string member, Func<CallMatcher> recordGetter, Func<IArgumentMatcher, CallMatcher> recordSetter)
    : ValueSetup<TValue, TGetFunction, TGetAction, TGetThrowFunction>(recordGetter, null, ResultKind.Value),
        IIndexerSetup<TValue, TGetFunction, TGetAction, TGetThrowFunction, TSetAction, TSetThrowFunction>
    where TGetFunction : Delegate
    where TGetAction : Delegate
    where TGetThrowFunction : Delegate
    where TSetAction : Delegate
    where TSetThrowFunction : Delegate
{
    public IVoidSetup<TSetAction, TSetThrowFunction> Set(TValue value)
    {
        var matcher = ArgumentPairing.PairSingle(member, value);
        return new VoidSetup<TSetAction, TSetThrowFunction>(() => recordSetter(matcher), this, ResultKind.Value);
    }
}
