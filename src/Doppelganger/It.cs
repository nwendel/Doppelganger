using System.Runtime.CompilerServices;
using Doppelganger.Matching;

namespace Doppelganger;

/// <summary>
/// Argument matchers for setups and verifications. Other arguments are plain values, matched by equality.
/// </summary>
public static class It
{
    /// <summary>
    /// Matches any value of type <typeparamref name="T"/>, including null. For an <c>out</c> parameter it leaves the
    /// value to the setup's delegate, or the default.
    /// </summary>
    public static Arg<T> IsAny<T>() => new(new AnyMatcher(typeof(T)));

    /// <summary>
    /// Matches values of type <typeparamref name="T"/> that satisfy <paramref name="predicate"/>.
    /// </summary>
    public static Arg<T> Is<T>(Func<T, bool> predicate, [CallerArgumentExpression(nameof(predicate))] string? predicateSource = null)
    {
        ArgumentNullException.ThrowIfNull(predicate);
        return new(new PredicateMatcher<T>(predicate, predicateSource));
    }

    /// <summary>
    /// Matches values equal to <paramref name="value"/>. Plain values convert to an argument by themselves, except for
    /// parameters typed as an interface or <see cref="object"/>, where C# does not allow the conversion.
    /// </summary>
    public static Arg<T> Is<T>(T value) => new(new ValueMatcher(value));
}
