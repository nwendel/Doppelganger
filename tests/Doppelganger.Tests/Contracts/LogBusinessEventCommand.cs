namespace Doppelganger.Tests.Contracts;

public sealed class LogBusinessEventCommand(string eventName) : BusinessCommand
{
    public string EventName { get; } = eventName;
}
