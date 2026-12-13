using System.Diagnostics.CodeAnalysis;

namespace Doppelganger.Isolation.Target;

/// <summary>
/// Statics of a generic type, which only Doppelganger.Isolation can mock, one instantiation at a time.
/// </summary>
[SuppressMessage("Design", "CA1000:Do not declare static members on generic types", Justification = "Statics of a generic type are what the tests mock.")]
public sealed class Defaults<T>
{
    public static T Value => throw new InvalidOperationException($"No default {typeof(T).Name}");

    public static T Create(string text) => throw new InvalidOperationException($"Can't create {typeof(T).Name} from {text}");

    public static bool TryCreate(string text, [MaybeNullWhen(false)] out T value) => throw new InvalidOperationException($"Can't create {typeof(T).Name} from {text}");

    public static TOther Convert<TOther>(T value) => throw new InvalidOperationException($"Can't convert {value} to {typeof(TOther).Name}");
}
