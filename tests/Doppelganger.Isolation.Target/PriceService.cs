namespace Doppelganger.Isolation.Target;

/// <summary>
/// Code under test that calls statics directly.
/// </summary>
public class PriceService
{
    public decimal Convert(decimal amount, string currency)
    {
        ExchangeRates.Log($"Converting {amount} to {currency}");
        return amount * ExchangeRates.Rate(currency);
    }

    public decimal Cross(decimal amount, string from, string to) => amount * ExchangeRates.Rate(from, to);

    public async Task<decimal> ConvertAsync(decimal amount, string currency) => amount * await ExchangeRates.RateAsync(currency).ConfigureAwait(false);

    public string Describe(decimal amount) => $"{amount} {ExchangeRates.BaseCurrency}";

    public void Rebase(string currency) => ExchangeRates.BaseCurrency = currency;

    public int Version() => ExchangeRates.Version;
}
