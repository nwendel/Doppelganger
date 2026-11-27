namespace Doppelganger.Generators;

/// <summary>
/// A list compared by its items, for the lists of the template models, so a model built again for an unchanged type
/// equals the one before and the incremental pipeline doesn't render it again. A <see cref="List{T}"/> to the templates,
/// as the models always gave them; it is filled when created and not changed after.
/// </summary>
internal sealed class EquatableList<T> : List<T>, IEquatable<EquatableList<T>>
{
    public EquatableList()
    {
    }

    public EquatableList(IEnumerable<T> items)
        : base(items)
    {
    }

    public bool Equals(EquatableList<T>? other)
    {
        if (ReferenceEquals(this, other))
        {
            return true;
        }

        if (other is null || other.Count != Count)
        {
            return false;
        }

        var comparer = EqualityComparer<T>.Default;
        for (var i = 0; i < Count; i++)
        {
            if (!comparer.Equals(this[i], other[i]))
            {
                return false;
            }
        }

        return true;
    }

    public override bool Equals(object? obj) => Equals(obj as EquatableList<T>);

    public override int GetHashCode()
    {
        var hash = 17;
        foreach (var item in this)
        {
            hash = unchecked((hash * 31) + (item is null ? 0 : EqualityComparer<T>.Default.GetHashCode(item)));
        }

        return hash;
    }
}
