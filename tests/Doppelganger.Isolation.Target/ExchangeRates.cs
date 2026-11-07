using System.Collections.Concurrent;

namespace Doppelganger.Isolation.Target;

/// <summary>
/// A class with static members, which only Doppelganger.Isolation can mock. The real ones fail, so a test sees whether
/// its mock answered.
/// </summary>
public sealed class ExchangeRates
{
    public static ConcurrentQueue<string> Logged { get; } = [];

    public static string BaseCurrency { get; set; } = "EUR";

    internal static int Version => 1;

    public static decimal Rate(string currency) => throw new InvalidOperationException($"No rate for {currency}");

    public static decimal Rate(string from, string to) => throw new InvalidOperationException($"No rate from {from} to {to}");

    public static Task<decimal> RateAsync(string currency) => Task.FromException<decimal>(new InvalidOperationException($"No rate for {currency}"));

    public static void Log(string message) => Logged.Enqueue(message);
}
