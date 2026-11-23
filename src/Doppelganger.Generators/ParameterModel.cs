namespace Doppelganger.Generators;

/// <summary>
/// A parameter. <paramref name="Pass"/> is how the recording call passes it (value, out, ref or in),
/// <paramref name="Modifier"/> is its modifier in a delegate signature, such as "ref ", or empty,
/// <paramref name="Declaration"/> is its declaration in a setup member, as on the interface, and <paramref name="Slot"/>
/// is the expression that hands its argument to <c>MockSupport</c>.
/// </summary>
internal sealed record ParameterModel(string Type, string Name, string Pass, int Ordinal, string Modifier, string Declaration, string Slot);
