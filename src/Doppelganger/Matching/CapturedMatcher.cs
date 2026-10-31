namespace Doppelganger.Matching;

/// <summary>
/// A matcher and the type it was made for. <paramref name="OutBox"/> is the variable an <c>out</c> matcher hands out.
/// </summary>
internal sealed record CapturedMatcher(IArgumentMatcher Matcher, Type Type, object? OutBox);
