using System.Runtime.CompilerServices;
using Doppelganger.Generated;

namespace Doppelganger.Matching;

/// <summary>
/// Pairs the matchers made while a setup member's arguments were evaluated with those arguments. A matcher returns
/// <c>default</c>, so each one belongs to an argument holding <c>default</c> of a type the matcher fits.
/// </summary>
internal static class ArgumentPairing
{
    /// <summary>
    /// One matcher per parameter of the member, for the arguments in <paramref name="slots"/>. The elements of a params
    /// argument are paired one by one.
    /// </summary>
    public static IArgumentMatcher[] Pair(string member, IReadOnlyList<Slot> slots)
    {
        var captured = MatcherCapture.Take();
        var known = MatcherCapture.TakePositions();

        // Every argument that can take a matcher: a plain argument, or one element of a params argument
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

                // Without element matchers, the collection is matched like any plain collection: by its elements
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

    /// <summary>
    /// A matcher of type <typeparamref name="T"/> for a single argument, such as the value of a property setter.
    /// </summary>
    public static IArgumentMatcher PairSingle<T>(string member, T value) => Pair(member, [Slot.Value(value)])[0];

    private static IArgumentMatcher?[] Assign(string member, List<CapturedMatcher> captured, List<(int Slot, int Element, object? Value, Type Type)> positions)
    {
        var assigned = new IArgumentMatcher?[positions.Count];
        if (captured.Count == 0)
        {
            return assigned;
        }

        // Matchers for every argument go in order
        if (captured.Count == positions.Count)
        {
            for (var i = 0; i < positions.Count; i++)
            {
                CheckType(member, captured[i], positions[i].Type);
                assigned[i] = captured[i].Matcher;
            }

            return assigned;
        }

        // Otherwise each matcher stands in for an argument holding default of a type it fits, in order
        var candidates = positions
            .Select((p, i) => (Position: p, Index: i))
            .Where(c => IsDefault(c.Position.Value, c.Position.Type) && captured.Any(m => Fits(m.Type, c.Position.Type)))
            .ToList();

        if (candidates.Count != captured.Count)
        {
            throw Ambiguous(member);
        }

        for (var i = 0; i < captured.Count; i++)
        {
            if (!Fits(captured[i].Type, candidates[i].Position.Type))
            {
                throw Ambiguous(member);
            }

            assigned[candidates[i].Index] = captured[i].Matcher;
        }

        return assigned;
    }

    /// <summary>
    /// Pairs the matchers with the arguments the generated interceptor found them in, in order. Every matcher must be one
    /// of those arguments, written directly in the call.
    /// </summary>
    private static IArgumentMatcher?[] AssignKnown(string member, List<CapturedMatcher> captured, List<(int Slot, int Element, object? Value, Type Type)> positions, IReadOnlyList<(int Slot, int Element)> known)
    {
        var assigned = new IArgumentMatcher?[positions.Count];
        if (captured.Count != known.Count)
        {
            throw new MockException($"The call to {member} made {captured.Count} matchers, but {known.Count} of its arguments are written as matchers. Write It.IsAny, It.Is and It.Out directly as the arguments of the call, not in a local, a helper method or another expression.");
        }

        for (var i = 0; i < known.Count; i++)
        {
            var index = positions.FindIndex(p => p.Slot == known[i].Slot && p.Element == known[i].Element);
            if (index < 0)
            {
                throw new MockException($"The matchers passed to {member} do not line up with its arguments. Write It.IsAny and It.Is directly as the arguments of the call.");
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
            throw new MockException($"A matcher for {Formatting.TypeName(matcher.Type)} was passed as an argument of type {Formatting.TypeName(type)} to {member}. Use It.Is and It.IsAny only as arguments of the mock's members, with the parameter's type or a type derived from it.");
        }
    }

    private static MockException Ambiguous(string member)
        => new($"The matchers passed to {member} cannot be paired with its arguments, because a plain argument equal to its type's default can't be told from a matcher's placeholder. Use It matchers for all of its arguments, such as It.Is(0) instead of 0, or plain values for all of them.");

    private static bool IsDefault(object? value, Type type)
        => value is null || (type.IsValueType && Nullable.GetUnderlyingType(type) is null && value.Equals(RuntimeHelpers.GetUninitializedObject(type)));

    // A matcher's type fits an argument when its placeholder converts to the argument's type without changing it
    private static bool Fits(Type matcher, Type argument)
        => argument.IsAssignableFrom(matcher)
            || Nullable.GetUnderlyingType(argument) == matcher
            || (argument.IsGenericParameter || matcher.IsGenericParameter);
}
