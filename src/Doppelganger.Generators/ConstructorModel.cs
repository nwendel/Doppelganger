namespace Doppelganger.Generators;

/// <summary>
/// A constructor of a mocked class, which gets a <c>New</c> member. <paramref name="Id"/> is its documentation comment ID
/// as a C# string literal, and <paramref name="Arguments"/> the parameter names, which the member passes on boxed.
/// </summary>
internal sealed record ConstructorModel(string Id, EquatableList<ParameterModel> Parameters, string Arguments, bool Oblivious);
