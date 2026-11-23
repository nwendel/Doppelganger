namespace Doppelganger.Generators;

/// <summary>
/// A delegate generated for a method whose parameters a Func or Action cannot take, such as out and ref parameters.
/// </summary>
internal sealed record CallbackModel(string MethodName, string Result, string Name, string TypeParameters, IReadOnlyList<ParameterModel> Parameters, string Constraints, bool Oblivious);
