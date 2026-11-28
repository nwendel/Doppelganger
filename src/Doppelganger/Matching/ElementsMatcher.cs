using System.Collections;

namespace Doppelganger.Matching;

// One matcher per element of a params argument
internal sealed class ElementsMatcher(IReadOnlyList<IArgumentMatcher> elements) : IArgumentMatcher
{
    public bool Matches(object? argument)
    {
        if (argument is not IEnumerable items)
        {
            return false;
        }

        var index = 0;
        foreach (var item in items)
        {
            if (index >= elements.Count || !elements[index].Matches(item))
            {
                return false;
            }

            index++;
        }

        return index == elements.Count;
    }

    public override string ToString() => string.Join(", ", elements);
}
