namespace Doppelganger.Tests.Contracts;

public interface ICalculator
{
    // Events of shapes other than EventHandler<TEventArgs> are what the event tests raise
    [System.Diagnostics.CodeAnalysis.SuppressMessage("Design", "CA1003:Use generic event handler instances", Justification = "Mocks must raise events of any delegate type; the tests cover a non-EventArgs payload.")]
    event EventHandler<int>? Calculated;

    [System.Diagnostics.CodeAnalysis.SuppressMessage("Design", "CA1003:Use generic event handler instances", Justification = "Mocks must raise events of any delegate type; the tests cover an event without a sender.")]
    event Action<string>? Logged;

    string? Name { get; set; }

    int this[int index] { get; set; }

    int Add(int a, int b);

    void Clear();

    bool TryParse(string text, out int value);

    bool Accumulate(ref int total, int value);

    Task<int> AddAsync(int a, int b);

    Task SaveAsync();

    ValueTask<string> GetNameAsync();
}
