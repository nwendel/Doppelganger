using Doppelganger.Generated;
using Doppelganger.Matching;

namespace Doppelganger.Setups;

internal sealed class IndexerSetup<TValue, TGetFunction, TSetAction>(Func<CallMatcher> recordGetter, Func<IArgumentMatcher, CallMatcher> recordSetter)
    : ValueSetup<TValue, TGetFunction>(recordGetter, null, ResultKind.Value), IIndexerSetup<TValue, TGetFunction, TSetAction>
    where TGetFunction : Delegate
    where TSetAction : Delegate
{
    public IVoidSetup<TSetAction> Set(Arg<TValue> value)
        => new VoidSetup<TSetAction>(() => recordSetter(((IMatcherSource)value).Matcher), this, ResultKind.Value);
}
