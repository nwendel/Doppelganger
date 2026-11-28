namespace Doppelganger.Generators;

// Pass is value, out, ref or in. Modifier is used in delegate signatures ("ref " or empty). Slot is the expression that
// hands the argument to MockSupport.
internal sealed record ParameterModel(string Type, string Name, string Pass, int Ordinal, string Modifier, string Declaration, string Slot);
