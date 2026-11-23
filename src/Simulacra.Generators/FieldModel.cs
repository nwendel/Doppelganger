namespace Simulacra.Generators;

/// <summary>
/// A static field holding a reflected interface or class method. <paramref name="Interface"/> and
/// <paramref name="ParameterTypes"/> are C# expressions for runtime types.
/// </summary>
internal sealed record FieldModel(string Name, string Interface, string MetadataName, int Arity, string ParameterTypes)
{
    /// <summary>
    /// The <c>SimulacrumReflection</c> method that looks it up: GetMethod for interfaces, GetDeclaredMethod for classes.
    /// </summary>
    public string Lookup { get; init; } = "GetMethod";
}
