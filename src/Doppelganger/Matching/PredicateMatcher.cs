namespace Doppelganger.Matching;

internal sealed class PredicateMatcher<T>(Func<T, bool> predicate, string? source) : IArgumentMatcher
{
    public bool Matches(object? argument) => argument switch
    {
        T value => predicate(value),
        null when default(T) is null => predicate(default!),
        _ => false,
    };

    public override string ToString() => $"It.Is<{Formatting.TypeName(typeof(T))}>({source ?? "predicate"})";
}
