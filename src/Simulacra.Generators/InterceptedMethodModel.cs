namespace Simulacra.Generators;

// A method that carries attributes marked [SimulacrumGenerator]: the expressions that find it at run time, and the
// attribute types its calls run through, in the order they are written
internal sealed record InterceptedMethodModel(
    string DeclaringType,
    string Name,
    int GenericParameterCount,
    string ParameterTypes,
    EquatableArray<string> AttributeTypes,
    EquatableArray<DiagnosticInfo> Diagnostics);
