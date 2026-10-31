namespace Simulacra.Tests.Contracts;

public interface ICalculator
{
    event EventHandler? TurnedOn;

    bool IsOn { get; }

    CalculatorMode Mode { get; set; }

    int? this[string name] { get; set; }

    int Add(int x, int y);

    int Add(int x, int y, int z);

    bool TryAdd(ref int x, ref int y, out int? z);

    void TurnOn();

    void Store(string name, int value);

    int? Recall(string name);
}

public enum CalculatorMode
{
    Standard,
    Scientific,
}
