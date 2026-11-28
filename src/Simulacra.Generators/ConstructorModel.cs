namespace Simulacra.Generators;

// Id is the base constructor's doc comment ID as a C# string literal. A sealed class's factory looks the constructor up
// by ParameterTypes instead.
internal sealed record ConstructorModel(string Id, string Parameters, string Arguments, string Casts, string ParameterTypes);
