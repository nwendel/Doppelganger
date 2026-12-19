namespace Doppelganger.Setups;

// Count is null for a step that answers every call
internal sealed record Step(Response Response, int? Count);
