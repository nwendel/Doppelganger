using Doppelganger.Generated;
using Doppelganger.Matching;

namespace Doppelganger.Setups;

/// <summary>
/// A property with a getter and a setter. Its getter is set up directly, and <see cref="Set"/> makes a setter setup.
/// </summary>
internal sealed class PropertySetup<TValue>(Func<CallMatcher> recordGetter, Func<IArgumentMatcher, CallMatcher> recordSetter)
    : ValueSetup<TValue, Func<TValue>>(recordGetter, null, ResultKind.Value), IPropertySetup<TValue>
{
    public IVoidSetup<Action<TValue>> Set(Arg<TValue> value)
        => new VoidSetup<Action<TValue>>(() => recordSetter(((IMatcherSource)value).Matcher), this, ResultKind.Value);
}
