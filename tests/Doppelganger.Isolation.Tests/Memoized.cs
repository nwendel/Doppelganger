namespace Doppelganger.Isolation.Tests;

// Each method counts how often its body runs, and is used by one test only, as tests run in parallel
public class Memoized
{
    private static int _squares;
    private static int _echoes;
    private static int _loads;
    private static int _outerCounts;
    private static int _innerCounts;
    private int _adds;

    public static int Squares => _squares;

    public static int Echoes => _echoes;

    public static int Loads => _loads;

    public static int OuterCounts => _outerCounts;

    public static int InnerCounts => _innerCounts;

    public int Adds => _adds;

    [Memoize]
    public static int Square(int value)
    {
        Interlocked.Increment(ref _squares);
        return value * value;
    }

    [Memoize]
    public static T Echo<T>(T value)
    {
        Interlocked.Increment(ref _echoes);
        return value;
    }

    [Memoize]
    public static async Task<int> LoadAsync(int id)
    {
        Interlocked.Increment(ref _loads);
        await Task.Yield();
        return id * 10;
    }

    [CountCalls]
    [Memoize]
    public static int CountedOutside(int value)
    {
        Interlocked.Increment(ref _outerCounts);
        return value;
    }

    [Memoize]
    [CountCalls]
    public static int CountedInside(int value)
    {
        Interlocked.Increment(ref _innerCounts);
        return value;
    }

    [CountCalls]
    public static bool TryDouble(ref int value, out string text)
    {
        value *= 2;
        text = value.ToString(System.Globalization.CultureInfo.InvariantCulture);
        return true;
    }

    [CountCalls]
    public static int Fail(int value) => throw new InvalidOperationException($"Failed {value}");

    [Memoize]
    public int Add(int value)
    {
        Interlocked.Increment(ref _adds);
        return value + 1;
    }
}
