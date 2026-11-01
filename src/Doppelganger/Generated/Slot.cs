using System.Collections;
using System.ComponentModel;
using System.Diagnostics.CodeAnalysis;
using Doppelganger.Matching;

namespace Doppelganger.Generated;

/// <summary>
/// An argument of a generated setup member, as it hands it to <see cref="MockSupport"/>. Not meant to be used directly.
/// </summary>
[EditorBrowsable(EditorBrowsableState.Never)]
[SuppressMessage("Performance", "CA1815:Override equals and operator equals on value types", Justification = "Never compared.")]
public readonly struct Slot
{
    private Slot(object? value, Type type, IArgumentMatcher? matcher, Type? elementType)
    {
        Argument = value;
        Type = type;
        Matcher = matcher;
        ElementType = elementType;
    }

    internal object? Argument { get; }

    internal Type Type { get; }

    /// <summary>
    /// The matcher of an <c>out</c> argument, which is known without pairing.
    /// </summary>
    internal IArgumentMatcher? Matcher { get; }

    /// <summary>
    /// The element type of a params parameter, whose elements are paired one by one.
    /// </summary>
    internal Type? ElementType { get; }

    internal bool IsOut => Matcher is not null;

    /// <summary>
    /// A by-value, <c>in</c> or <c>ref</c> argument.
    /// </summary>
    public static Slot Value<T>(T value) => new(value, typeof(T), null, null);

    /// <summary>
    /// An <c>out</c> argument: the value <see cref="Arguments.Out{T}(T)"/> gave the variable, or anything.
    /// </summary>
    public static Slot Out<T>(ref T value) => new(null, typeof(T), MatcherCapture.TakeOut(ref value) ?? new AnyMatcher(typeof(T)), null);

    /// <summary>
    /// A params argument, with elements of type <typeparamref name="TElement"/>.
    /// </summary>
    public static Slot Params<TCollection, TElement>(TCollection items) => new(items, typeof(TCollection), null, typeof(TElement));

    /// <summary>
    /// The elements of a params argument, or null when it is null or not a params argument.
    /// </summary>
    internal IReadOnlyList<object?>? Elements => ElementType is not null && Argument is IEnumerable items ? [.. items.Cast<object?>()] : null;
}
