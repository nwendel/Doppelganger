using System.ComponentModel;
using System.Diagnostics.CodeAnalysis;
using Doppelganger.Matching;

namespace Doppelganger;

/// <summary>
/// An argument in a setup or verification: a plain value, which converts implicitly, or a matcher from <see cref="It"/>.
/// <c>out</c> and <c>ref</c> parameters take one too: a value for an <c>out</c> parameter is the value a setup assigns.
/// </summary>
[SuppressMessage("Performance", "CA1815:Override equals and operator equals on value types", Justification = "An argument is a matcher, not a value; comparing two is meaningless.")]
public readonly struct Arg<T> : IArgument, IMatcherSource
{
    private readonly IArgumentMatcher? _matcher;

    internal Arg(IArgumentMatcher matcher) => _matcher = matcher;

    IArgumentMatcher IMatcherSource.Matcher => _matcher ?? new ValueMatcher(default(T));

    public static implicit operator Arg<T>(T value) => new(new ValueMatcher(value));

    /// <inheritdoc/>
    [EditorBrowsable(EditorBrowsableState.Never)]
    public override string ToString() => ((IMatcherSource)this).Matcher.ToString()!;
}

/// <summary>
/// Any <see cref="Arg{T}"/>, as generated code passes them on.
/// </summary>
[EditorBrowsable(EditorBrowsableState.Never)]
public interface IArgument
{
}

internal interface IMatcherSource
{
    IArgumentMatcher Matcher { get; }
}
