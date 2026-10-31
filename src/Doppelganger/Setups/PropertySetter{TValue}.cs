using Doppelganger.Generated;
using Doppelganger.Matching;

namespace Doppelganger.Setups;

internal sealed class PropertySetter<TValue>(string member, Func<IArgumentMatcher, CallMatcher> recordSetter) : IPropertySetter<TValue>
{
    public IVoidSetup<Action<TValue>, Func<TValue, Exception>> Set(TValue value)
    {
        var matcher = ArgumentPairing.PairSingle(member, value);
        return new VoidSetup<Action<TValue>, Func<TValue, Exception>>(() => recordSetter(matcher), this, ResultKind.Value);
    }
}
