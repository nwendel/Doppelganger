using Doppelganger.Isolation.Target.Statics;

namespace Doppelganger.Isolation.Target;

/// <summary>
/// Code under test that reaches statics directly, through .NET's own code, and through method groups.
/// </summary>
public class Timekeeper
{
    public DateTime Stamp() => DateTime.UtcNow;

    // DateTimeOffset.UtcNow reads DateTime.UtcNow inside .NET
    public DateTimeOffset Offset() => DateTimeOffset.UtcNow;

    // A static extension member whose own code reads DateTime.Today
    public DateTime Due() => DateTime.Tomorrow;

    public bool Exists(string path) => File.Exists(path);

    public string[] Existing(IEnumerable<string> paths) => [.. paths.Where(File.Exists)];

    public string Combine(string folder, string name) => Path.Combine(folder, name);

    public decimal[] Inverses(IEnumerable<string> currencies) => [.. currencies.Select(ExchangeRates.Inverse)];
}
