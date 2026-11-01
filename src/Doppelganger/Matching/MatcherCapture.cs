using System.Globalization;
using System.Runtime.CompilerServices;

namespace Doppelganger.Matching;

/// <summary>
/// The matchers <see cref="Arguments"/> has made on this thread since the last setup member call took them. A matcher returns
/// a placeholder value, so the setup member pairs the matchers with its arguments by position and type.
/// </summary>
internal static class MatcherCapture
{
    [ThreadStatic]
    private static List<CapturedMatcher>? _matchers;

    // The arguments of the next setup member call that are matchers, as an interceptor generated for the call found them
    [ThreadStatic]
    private static IReadOnlyList<(int Slot, int Element)>? _positions;

    public static int Count => _matchers?.Count ?? 0;

    public static void Push(IArgumentMatcher matcher, Type type, object? outBox = null)
        => (_matchers ??= []).Add(new CapturedMatcher(matcher, type, outBox));

    /// <summary>
    /// Takes the matcher <see cref="Arguments.Out{T}(T)"/> made for the variable <paramref name="value"/> refers to, if any.
    /// </summary>
    public static IArgumentMatcher? TakeOut<T>(ref T value)
    {
        if (_matchers is null)
        {
            return null;
        }

        for (var i = 0; i < _matchers.Count; i++)
        {
            if (_matchers[i].OutBox is StrongBox<T> box && Unsafe.AreSame(ref value, ref box.Value!))
            {
                var matcher = _matchers[i].Matcher;
                _matchers.RemoveAt(i);
                return matcher;
            }
        }

        return null;
    }

    public static List<CapturedMatcher> Take()
    {
        var matchers = _matchers ?? [];
        _matchers = null;
        return matchers;
    }

    /// <summary>
    /// Sets the argument positions of the matchers in the next setup member call, in the order they are evaluated:
    /// <c>"1"</c> for the second argument, <c>"2.0"</c> for the first element of a params argument, separated by
    /// <c>";"</c>.
    /// </summary>
    public static void SetPositions(string positions)
    {
        var parsed = new List<(int Slot, int Element)>();
        foreach (var position in positions.Split([';'], StringSplitOptions.RemoveEmptyEntries))
        {
            var parts = position.Split('.');
            parsed.Add((int.Parse(parts[0], CultureInfo.InvariantCulture), parts.Length > 1 ? int.Parse(parts[1], CultureInfo.InvariantCulture) : -1));
        }

        _positions = parsed;
    }

    public static IReadOnlyList<(int Slot, int Element)>? TakePositions()
    {
        var positions = _positions;
        _positions = null;
        return positions;
    }

    public static void Clear()
    {
        _matchers = null;
        _positions = null;
    }
}
