namespace Doppelganger.Isolation.Target;

/// <summary>
/// A sealed dependency: no subclass can stand in for it, so only Doppelganger.Isolation can mock it.
/// </summary>
public sealed class TaxTable
{
    private readonly string _country;

    public TaxTable(string country)
    {
        _country = country;
    }

    [System.Diagnostics.CodeAnalysis.SuppressMessage("Design", "CA1003:Use generic event handler instances", Justification = "The tests raise an event with a decimal payload.")]
    public event EventHandler<decimal>? RateChanged;

    public decimal Rate(string category) => throw new InvalidOperationException($"No tax rates for {category} in {_country}");

    public bool TryRate(string category, out decimal rate) => throw new InvalidOperationException($"No tax rates for {category} in {_country}");

    public decimal Lookup<TKey>(TKey key)
        where TKey : notnull
        => throw new InvalidOperationException($"No tax rate for {key} in {_country}");

    public void Change(decimal rate) => RateChanged?.Invoke(this, rate);

    public override bool Equals(object? obj) => obj is TaxTable other && other._country == _country;

    public override int GetHashCode() => _country.GetHashCode(StringComparison.Ordinal);

    public override string ToString() => $"TaxTable({_country})";
}
