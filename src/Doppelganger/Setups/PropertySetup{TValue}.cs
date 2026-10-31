using Doppelganger.Generated;
using Doppelganger.Matching;

namespace Doppelganger.Setups;

/// <summary>
/// A property with a getter and a setter. Its getter is set up directly, and <see cref="Set"/> makes a setter setup.
/// </summary>
/// <remarks>
/// A getter takes no arguments, so both <c>ThrowsUsing</c> overloads take a <c>Func&lt;Exception&gt;</c>. Which one the
/// runtime picks does not matter: both call it on every matching call.
/// </remarks>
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
