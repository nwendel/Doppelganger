namespace Doppelganger.Isolation.Target;

/// <summary>
/// A sealed class whose constructor validates its argument and calls one of its own members.
/// </summary>
public sealed class Thermostat
{
    private readonly string _room;

    public Thermostat(string room)
    {
        ArgumentException.ThrowIfNullOrEmpty(room);
        _room = room;
        InitialReading = Read();
    }

    // A field, so a test can see what the constructor read without calling a mocked member
    [System.Diagnostics.CodeAnalysis.SuppressMessage("Design", "CA1051:Do not declare visible instance fields", Justification = "Shows what the constructor read, without going through a mocked getter.")]
    [System.Diagnostics.CodeAnalysis.SuppressMessage("StyleCop.CSharp.MaintainabilityRules", "SA1401:FieldsMustBePrivate", Justification = "Shows what the constructor read, without going through a mocked getter.")]
    public readonly decimal InitialReading;

    public decimal Read() => throw new InvalidOperationException($"No sensor in {_room}");
}
