namespace Doppelganger.Isolation.Target;

/// <summary>
/// A dependency with non-virtual members, as production code often has: they need a database, so a test can only
/// replace them with Doppelganger.Isolation.
/// </summary>
public class InvoiceRepository
{
    private readonly string _connectionString;

    public InvoiceRepository(string connectionString)
    {
        _connectionString = connectionString;
    }

    public string ConnectionString => _connectionString;

    public string Name
    {
        get => throw new InvalidOperationException($"Can't read the name from {_connectionString}");
        set => throw new InvalidOperationException($"Can't write the name to {_connectionString}");
    }

    public Invoice Load(int id) => throw new InvalidOperationException($"Can't load invoice {id} from {_connectionString}");

    public bool TryLoad(int id, out Invoice? invoice) => throw new InvalidOperationException($"Can't load invoice {id} from {_connectionString}");

    public void Renumber(ref int id) => throw new InvalidOperationException($"Can't renumber invoice {id} in {_connectionString}");

    public decimal Discount(in decimal amount) => throw new InvalidOperationException($"Can't look up the discount for {amount} in {_connectionString}");

    public virtual void MarkSent(int id) => throw new InvalidOperationException($"Can't mark invoice {id} as sent in {_connectionString}");

    // Only visible to the tests through [InternalsVisibleTo]
    internal int Pending() => throw new InvalidOperationException($"Can't count pending invoices in {_connectionString}");

    // Reads the field rather than ConnectionString, whose getter a mock replaces
    public override string ToString() => $"InvoiceRepository({_connectionString})";
}
