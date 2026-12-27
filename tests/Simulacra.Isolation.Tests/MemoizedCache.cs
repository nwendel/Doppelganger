namespace Simulacra.Isolation.Tests;

// A generic type's methods are rewritten once for all its instantiations; each instantiation has its own counts
internal sealed class MemoizedCache<T>
{
    private static int _loads;
    private static int _pairs;
    private int _gets;

    public static int Loads => _loads;

    public static int Pairs => _pairs;

    public int Gets => _gets;

    [Memoize]
    public static string Load(int id)
    {
        Interlocked.Increment(ref _loads);
        return $"{typeof(T).Name} {id}";
    }

    [Memoize]
    public static KeyValuePair<T, TValue> Pair<TValue>(T key, TValue value)
    {
        Interlocked.Increment(ref _pairs);
        return new(key, value);
    }

    [Memoize]
    public T Get(T value)
    {
        Interlocked.Increment(ref _gets);
        return value;
    }

    public static class Entry
    {
        private static int _reads;

        public static int Reads => _reads;

        [Memoize]
        public static List<T> Read(T[] values)
        {
            Interlocked.Increment(ref _reads);
            return [.. values];
        }
    }
}
