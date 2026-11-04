namespace Doppelganger.Isolation.Target;

/// <summary>
/// Code under test: calls <see cref="Calculator"/> from inside the production assembly, not from the test.
/// </summary>
public class InvoiceService(Calculator calculator)
{
    public int Total(int net, int tax) => calculator.Add(net, tax);
}
