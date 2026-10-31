namespace Doppelganger.Tests.Contracts;

public sealed class ScheduledAction(int id) : IEntity<int>
{
    public int Id { get; } = id;
}
