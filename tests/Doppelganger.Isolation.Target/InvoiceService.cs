namespace Doppelganger.Isolation.Target;

/// <summary>
/// Code under test: calls its dependencies from inside the production assembly, not from the test.
/// </summary>
public class InvoiceService(Calculator calculator)
{
    public int Total(int net, int tax) => calculator.Add(net, tax);

    public DateTime Stamp() => DateTime.Now;

    public void Send(string to)
    {
        var mailer = new Mailer("smtp.example.com");
        mailer.Send(to, $"Invoice {Stamp():yyyy-MM-dd}");
    }
}
