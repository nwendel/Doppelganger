using Doppelganger.Generated;
using Doppelganger.Matching;

namespace Doppelganger.Setups;

internal sealed class IndexerSetter<TValue, TSetAction>(Func<IArgumentMatcher, CallMatcher> recordSetter) : IIndexerSetter<TValue, TSetAction>
    where TSetAction : Delegate
{
    public IVoidSetup<TSetAction> Set(Arg<TValue> value)
        => new VoidSetup<TSetAction>(() => recordSetter(((IMatcherSource)value).Matcher), this, ResultKind.Value);
}
