using System.Collections;

namespace Doppelganger.Matching;

// Collections, such as params arrays, compare by elements
internal sealed class ValueMatcher(object? value) : IArgumentMatcher
{
    public object? Value { get; } = value;

    public bool Matches(object? argument) => AreEqual(Value, argument);

    private static bool AreEqual(object? expected, object? actual)
    {
        if (Equals(expected, actual))
        {
            return true;
        }

        if (expected is string || actual is string || expected is not IEnumerable expectedItems || actual is not IEnumerable actualItems)
        {
            return false;
        }

        var actualEnumerator = actualItems.GetEnumerator();
        try
        {
            foreach (var item in expectedItems)
            {
                if (!actualEnumerator.MoveNext() || !AreEqual(item, actualEnumerator.Current))
                {
                    return false;
                }
            }

            return !actualEnumerator.MoveNext();
        }
        finally
        {
            (actualEnumerator as IDisposable)?.Dispose();
        }
    }

    public override string ToString() => Formatting.Value(Value);
}
