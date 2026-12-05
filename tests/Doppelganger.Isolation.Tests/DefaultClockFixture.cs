namespace Doppelganger.Isolation.Tests;

// A clock without setups, shared by the tests of a class: the user's own reads of it get the default, while the test
// framework's own reads stay real
public sealed class DefaultClockFixture : IDisposable
{
    public StaticMock<DateTime> Clock { get; } = new();

    public void Dispose() => Clock.Dispose();
}
