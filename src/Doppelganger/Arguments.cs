using System.Runtime.CompilerServices;
using Doppelganger.Matching;

namespace Doppelganger;

/// <summary>
/// Argument matchers for setups and verifications, written as <c>using static Doppelganger.Arguments;</c>. Other
/// arguments are plain values, matched by equality.
/// </summary>
/// <remarks>
/// A matcher returns a placeholder, <c>default</c>. Write matchers directly as arguments of the mock's members in inline
/// <c>Setup</c> and <c>Verify</c> lambdas, where the generated interceptor tells the runtime which arguments they are.
/// </remarks>
public static class Arguments
{
    /// <summary>
    /// Matches any value of type <typeparamref name="T"/>, including null.
    /// </summary>
    public static T Any<T>()
    {
        MatcherCapture.Push(new AnyMatcher(typeof(T)), typeof(T));
        return default!;
    }

    /// <summary>
    /// Matches values of type <typeparamref name="T"/> that satisfy <paramref name="predicate"/>. For a parameter of a
    /// base type, only arguments of type <typeparamref name="T"/> match.
    /// </summary>
    public static T Any<T>(Func<T, bool> predicate, [CallerArgumentExpression(nameof(predicate))] string? predicateSource = null)
    {
        ArgumentNullException.ThrowIfNull(predicate);
        MatcherCapture.Push(new PredicateMatcher<T>(predicate, predicateSource), typeof(T));
        return default!;
    }

    /// <summary>
    /// Matches values not equal to <paramref name="value"/>, including null when <paramref name="value"/> is not null.
    /// </summary>
    public static T Not<T>(T value)
    {
        MatcherCapture.Push(new NotMatcher(value), typeof(T));
        return default!;
    }

    /// <summary>
    /// The value a setup assigns to an <c>out</c> parameter: <c>b.TryParse("1", out Out(42))</c>. Without it, as in
    /// <c>out _</c> or <c>out var value</c>, the parameter is left to the setup's delegate, or the default.
    /// </summary>
    public static ref T Out<T>(T value)
    {
        var box = new StrongBox<T>();
        MatcherCapture.Push(new OutputMatcher(value), typeof(T), box);
        return ref box.Value!;
    }

    /// <summary>
    /// A variable for a <c>ref</c> argument holding <paramref name="value"/>: <c>ref Ref(5)</c> matches 5, and
    /// <c>ref Ref(Any&lt;int&gt;())</c> anything. A local passed as <c>ref local</c> matches its current value.
    /// </summary>
    public static ref T Ref<T>(T value) => ref new StrongBox<T>(value).Value!;
}
