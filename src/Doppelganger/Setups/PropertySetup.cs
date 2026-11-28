using Doppelganger.Generated;
using Doppelganger.Matching;

namespace Doppelganger.Setups;

// A getter takes no arguments, so both ThrowsUsing overloads take a Func<Exception>. Which one gets picked doesn't
// matter.
#pragma warning disable CS1956 // Member implements interface member with multiple matches at run-time
internal sealed class PropertySetup<TValue>(string member, Func<CallMatcher> recordGetter, Func<IArgumentMatcher, CallMatcher> recordSetter)
    : ValueSetup<TValue, Func<TValue>, Action, Func<Exception>>(recordGetter, null, ResultKind.Value), IPropertySetup<TValue>
{
    public IVoidSetup<Action<TValue>, Func<TValue, Exception>> Set(TValue value)
    {
        var matcher = ArgumentPairing.PairSingle(member, value);
        return new VoidSetup<Action<TValue>, Func<TValue, Exception>>(() => recordSetter(matcher), this, ResultKind.Value);
    }
}
#pragma warning restore CS1956
