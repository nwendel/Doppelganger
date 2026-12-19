namespace Doppelganger.Generators;

// Pass is value, out, ref or in. Modifier is used in delegate signatures ("ref " or empty). Slot is the expression that
// hands the argument to MockSupport. CallType is the type of the placeholder argument in the recorded call: Type, but
// object for dynamic, which would bind the call at run time, past the mock.
internal sealed record ParameterModel(string Type, string CallType, string Name, string Pass, int Ordinal, string Modifier, string Declaration, string Slot);
