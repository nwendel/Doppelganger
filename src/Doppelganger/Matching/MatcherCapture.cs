using System.Globalization;
using System.Runtime.CompilerServices;

namespace Doppelganger.Matching;

// Matchers made on this thread since the last setup member call. Matchers return placeholders, so they're paired with
// arguments by position and type.
internal static class MatcherCapture
{
    [ThreadStatic]
    private static List<CapturedMatcher>? _matchers;

    // Set by the generated interceptor for the next setup member call
    [ThreadStatic]
    private static IReadOnlyList<(int Slot, int Element)>? _positions;

    public static int Count => _matchers?.Count ?? 0;

    public static void Push(IArgumentMatcher matcher, Type type, object? outBox = null)
        => (_matchers ??= []).Add(new CapturedMatcher(matcher, type, outBox));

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

    // In evaluation order, separated by ";": "1" is the second argument, "2.0" the first element of a params argument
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
