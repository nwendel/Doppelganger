namespace Doppelganger.Generators;

// Id is the doc comment ID as a C# string literal; Arguments are passed on boxed
internal sealed record ConstructorModel(string Id, EquatableList<ParameterModel> Parameters, string Arguments, bool Oblivious);
