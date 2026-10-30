namespace Doppelganger.Tests.Contracts;

public interface ICalculator
{
    event EventHandler<int>? Calculated;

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
