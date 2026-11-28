namespace Doppelganger.Matching;

// OutBox is the variable an out matcher hands out
internal sealed record CapturedMatcher(IArgumentMatcher Matcher, Type Type, object? OutBox);
