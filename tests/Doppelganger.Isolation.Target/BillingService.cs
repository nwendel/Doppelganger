namespace Doppelganger.Isolation.Target;

/// <summary>
/// Code under test: calls its dependencies' non-virtual members from inside the production assembly.
/// </summary>
public class BillingService(InvoiceRepository repository, TaxTable taxes)
{
    public decimal Bill(int id)
    {
        var invoice = repository.Load(id);
        var total = invoice.Amount * (1 + taxes.Rate("standard"));
        repository.MarkSent(id);
        return total;
    }

    public string Describe() => $"{repository.Name}: {repository.Pending()} pending";
}
