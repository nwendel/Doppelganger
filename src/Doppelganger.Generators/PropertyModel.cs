namespace Doppelganger.Generators;

// Kind is property or indexer; only indexers have Parameters
internal sealed record PropertyModel(string Kind, string Name, string Member, string Type, bool CanGet, bool CanSet, EquatableList<ParameterModel> Parameters, bool Oblivious);
