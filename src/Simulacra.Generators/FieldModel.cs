namespace Simulacra.Generators;

internal sealed record FieldModel(string Name, string Interface, string MetadataName, int Arity, string ParameterTypes)
{
    // GetMethod for interfaces, GetDeclaredMethod for classes
    public string Lookup { get; init; } = "GetMethod";
}
