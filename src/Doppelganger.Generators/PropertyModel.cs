namespace Doppelganger.Generators;

/// <summary>
/// A property or an indexer, as <paramref name="Kind"/> says, which <paramref name="Member"/> names in messages. Only an
/// indexer has <paramref name="Parameters"/>. <paramref name="Oblivious"/> is true for one declared in a
/// nullable-oblivious context.
/// </summary>
internal sealed record PropertyModel(string Kind, string Name, string Member, string Type, bool CanGet, bool CanSet, EquatableList<ParameterModel> Parameters, bool Oblivious);
