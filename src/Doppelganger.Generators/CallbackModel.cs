namespace Doppelganger.Generators;

// Delegate for a method a Func or Action can't express, such as one with out or ref parameters
internal sealed record CallbackModel(string MethodName, string Result, string Name, string TypeParameters, EquatableList<ParameterModel> Parameters, string Constraints, bool Oblivious);
