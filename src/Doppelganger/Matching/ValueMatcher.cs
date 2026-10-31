using System.Collections;

namespace Doppelganger.Matching;

/// <summary>
/// Matches values equal to <see cref="Value"/>. Collections, such as the arrays params parameters take, are equal when
/// their elements are.
/// </summary>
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
