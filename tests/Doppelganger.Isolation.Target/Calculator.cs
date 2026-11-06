namespace Doppelganger.Isolation.Target;

public class Calculator
{
    public int Add(int a, int b) => a + b;

    public string Describe(int value) => $"Value {value}";

    public void Reset() => Resets++;

    public int Resets { get; private set; }
}
