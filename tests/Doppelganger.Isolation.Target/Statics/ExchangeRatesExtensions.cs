namespace Doppelganger.Isolation.Target.Statics;

/// <summary>
/// Static extension members for one of the app's own classes, an overload pair that fails like its statics do.
/// </summary>
public static class ExchangeRatesExtensions
{
    extension(ExchangeRates)
    {
        public static decimal Inverse(string currency) => 1 / ExchangeRates.Rate(currency);

        public static decimal Inverse(string from, string to) => 1 / ExchangeRates.Rate(from, to);

        public static bool TryInverse(string currency, out decimal rate)
        {
            rate = 1 / ExchangeRates.Rate(currency);
            return true;
        }
    }
}
