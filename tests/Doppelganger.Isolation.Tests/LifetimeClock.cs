using Doppelganger.Isolation.Target;

namespace Doppelganger.Isolation.Tests;

/// <summary>
/// The clock the xUnit lifetime tests mock: static mocks created where xUnit sets up a test, rather than in the test
/// method. A mock is active in the async flow that created it.
/// </summary>
internal static class LifetimeClock
{
    public static DateTime FixedNow { get; } = new(2026, 11, 15, 9, 0, 0, DateTimeKind.Local);

    public static DateTime Stamp() => new InvoiceService(new Calculator()).Stamp();
}
