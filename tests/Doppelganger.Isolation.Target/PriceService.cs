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

    public decimal? TryConvert(decimal amount, string currency) => ExchangeRates.TryRate(currency, out var rate) ? amount * rate : null;

    public decimal Rounded(decimal amount)
    {
        ExchangeRates.Round(ref amount);
        return amount;
    }

    public decimal WithFee(decimal amount) => amount + ExchangeRates.Fee(in amount);

    public string Setting(string key) => AppSettings.TryRead(key, out var value) ? value : "(none)";

    public string Describe(decimal amount) => $"{amount} {ExchangeRates.BaseCurrency}";

    public void Rebase(string currency) => ExchangeRates.BaseCurrency = currency;

    public int Version() => ExchangeRates.Version;
}
