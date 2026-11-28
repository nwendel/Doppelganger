using Doppelganger.Generated;

namespace Doppelganger.Matching;

// Uses the positions the generated interceptor reports. Without them, matchers can only be paired when every argument
// is one.
internal static class ArgumentPairing
{
    public static IArgumentMatcher[] Pair(string member, IReadOnlyList<Slot> slots)
    {
        var captured = MatcherCapture.Take();
        var known = MatcherCapture.TakePositions();

        var positions = new List<(int Slot, int Element, object? Value, Type Type)>();
        for (var i = 0; i < slots.Count; i++)
        {
            var slot = slots[i];
            if (slot.IsOut)
            {
                continue;
            }

            if (slot.Elements is { } elements)
            {
                for (var e = 0; e < elements.Count; e++)
                {
                    positions.Add((i, e, elements[e], slot.ElementType!));
                }
            }
            else
            {
                positions.Add((i, -1, slot.Argument, slot.Type));
            }
        }

        var assigned = known is null ? Assign(member, captured, positions) : AssignKnown(member, captured, positions, known);

        var result = new IArgumentMatcher[slots.Count];
        for (var i = 0; i < slots.Count; i++)
        {
            var slot = slots[i];
            if (slot.IsOut)
            {
                result[i] = slot.Matcher!;
                continue;
            }

            if (slot.Elements is { } elements)
            {
                var elementMatchers = new IArgumentMatcher?[elements.Count];
                for (var p = 0; p < positions.Count; p++)
                {
                    if (positions[p].Slot == i && assigned[p] is { } matcher)
                    {
                        elementMatchers[positions[p].Element] = matcher;
                    }
                }

                // No element matchers: match the collection by its elements
                result[i] = elementMatchers.Any(static m => m is not null)
                    ? new ElementsMatcher([.. elementMatchers.Select((m, e) => m ?? new ValueMatcher(elements[e]))])
                    : new ValueMatcher(slot.Argument);
                continue;
            }

            var index = positions.FindIndex(p => p.Slot == i);
            result[i] = assigned[index] ?? new ValueMatcher(slot.Argument);
        }

        return result;
    }

    public static IArgumentMatcher PairSingle<T>(string member, T value) => Pair(member, [Slot.Value(value)])[0];

    private static IArgumentMatcher?[] Assign(string member, List<CapturedMatcher> captured, List<(int Slot, int Element, object? Value, Type Type)> positions)
    {
        var assigned = new IArgumentMatcher?[positions.Count];
        if (captured.Count == 0)
        {
            return assigned;
        }

        if (captured.Count == positions.Count)
        {
            for (var i = 0; i < positions.Count; i++)
            {
                CheckType(member, captured[i], positions[i].Type);
                assigned[i] = captured[i].Matcher;
            }

            return assigned;
        }

        // A placeholder can't be told from a plain value, so only the interceptor knows which arguments are matchers
        throw new MockException($"The matchers passed to {member} cannot be paired with its arguments, because the call was not intercepted. Write the setup as an inline lambda, such as Setup(b => b.Add(0, Any<int>())), rather than a method group, or use matchers for all of its arguments.");
    }

    private static IArgumentMatcher?[] AssignKnown(string member, List<CapturedMatcher> captured, List<(int Slot, int Element, object? Value, Type Type)> positions, IReadOnlyList<(int Slot, int Element)> known)
    {
        var assigned = new IArgumentMatcher?[positions.Count];
        if (captured.Count != known.Count)
        {
            throw new MockException($"The call to {member} made {captured.Count} matchers, but {known.Count} of its arguments are written as matchers. Write Any, Not and Out directly as the arguments of the call, not in a local, a helper method or another expression.");
        }

        for (var i = 0; i < known.Count; i++)
        {
            var index = positions.FindIndex(p => p.Slot == known[i].Slot && p.Element == known[i].Element);
            if (index < 0)
            {
                throw new MockException($"The matchers passed to {member} do not line up with its arguments. Write Any and Not directly as the arguments of the call.");
            }

            CheckType(member, captured[i], positions[index].Type);
            assigned[index] = captured[i].Matcher;
        }

        return assigned;
    }

    private static void CheckType(string member, CapturedMatcher matcher, Type type)
    {
        if (!Fits(matcher.Type, type))
        {
            throw new MockException($"A matcher for {Formatting.TypeName(matcher.Type)} was passed as an argument of type {Formatting.TypeName(type)} to {member}. Use Any and Not only as arguments of the mock's members, with the parameter's type or a type derived from it.");
        }
    }

    // The matcher's placeholder must convert to the argument's type without changing
    private static bool Fits(Type matcher, Type argument)
        => argument.IsAssignableFrom(matcher)
            || Nullable.GetUnderlyingType(argument) == matcher
            || (argument.IsGenericParameter || matcher.IsGenericParameter);
}
