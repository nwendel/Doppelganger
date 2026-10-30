using Doppelganger.Generated;
using Doppelganger.Matching;

namespace Doppelganger.Setups;

internal sealed class PropertySetter<TValue>(Func<IArgumentMatcher, CallMatcher> recordSetter) : IPropertySetter<TValue>
{
    public IVoidSetup<Action<TValue>> Set(Arg<TValue> value)
        => new VoidSetup<Action<TValue>>(() => recordSetter(((IMatcherSource)value).Matcher), this, ResultKind.Value);
}
