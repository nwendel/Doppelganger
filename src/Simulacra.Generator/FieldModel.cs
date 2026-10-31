namespace Simulacra.Generator;

/// <summary>
/// A static field holding a reflected interface method. <paramref name="Interface"/> and <paramref name="ParameterTypes"/>
/// are C# expressions for runtime types.
/// </summary>
internal sealed record FieldModel(string Name, string Interface, string MetadataName, int Arity, string ParameterTypes);
