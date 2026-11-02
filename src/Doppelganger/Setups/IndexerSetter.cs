using Doppelganger.Generated;
using Doppelganger.Matching;

namespace Doppelganger.Setups;

internal sealed class IndexerSetter<TValue, TSetAction, TSetThrowFunction>(string member, Func<IArgumentMatcher, CallMatcher> recordSetter) : IIndexerSetter<TValue, TSetAction, TSetThrowFunction>
    where TSetAction : Delegate
    where TSetThrowFunction : Delegate
{
    public IVoidSetup<TSetAction, TSetThrowFunction> Set(TValue value)
    {
        var matcher = ArgumentPairing.PairSingle(member, value);
        return new VoidSetup<TSetAction, TSetThrowFunction>(() => recordSetter(matcher), this, ResultKind.Value);
    }
}
