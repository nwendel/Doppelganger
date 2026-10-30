namespace Doppelganger.Matching;

internal sealed class AnyMatcher(Type type) : IArgumentMatcher
{
    public bool Matches(object? argument) => argument is null || type.IsInstanceOfType(argument);

    public override string ToString() => $"It.IsAny<{Formatting.TypeName(type)}>()";
}
