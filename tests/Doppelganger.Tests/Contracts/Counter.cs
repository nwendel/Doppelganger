namespace Doppelganger.Tests.Contracts;

/// <summary>
/// A class with overloaded constructors, a default and a params argument, and virtual properties, indexers, events and
/// generic methods.
/// </summary>
public class Counter
{
    public Counter()
        : this(0)
    {
    }

    public Counter(int start, int step = 1, params string[] tags)
    {
        Start = start;
        Step = step;
        Tags = tags;
    }

    public Counter(string name)
    {
        Name = name;
    }

    [System.Diagnostics.CodeAnalysis.SuppressMessage("Design", "CA1003:Use generic event handler instances", Justification = "The tests raise an event with an int payload.")]
    [System.Diagnostics.CodeAnalysis.SuppressMessage("Design", "CA1070:Do not declare event fields as virtual", Justification = "The tests cover mocking a virtual event.")]
    public virtual event EventHandler<int>? Counted;

    public string? Name { get; }

    public int Start { get; }

    public int Step { get; } = 1;

    public IReadOnlyList<string> Tags { get; } = [];

    public virtual string? Label { get; set; }

    public virtual int this[int index]
    {
        get => index * Step;
        set => Counted?.Invoke(this, value);
    }

    public virtual int Next(int by) => Start + (by * Step);

    // Non-virtual: always runs this code, which calls the mocked Next
    public int NextTen() => Next(1) * 10;

    public virtual T Echo<T>(T value) => value;

    public virtual void Reset()
    {
    }

    public sealed override string ToString() => $"Counter from {Start}";
}
