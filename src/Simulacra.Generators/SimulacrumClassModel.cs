namespace Simulacra.Generators;

/// <summary>
/// The model <c>Templates/Simulacrum.scriban</c> renders. Scriban reads the properties in snake_case. For a class,
/// <paramref name="Bases"/> is the class, and <paramref name="Constructors"/> has one item per base constructor.
/// </summary>
internal sealed record SimulacrumClassModel(string Version, string ClassName, string Bases, IReadOnlyList<FieldModel> Fields, IReadOnlyList<object> Members, bool IsClass, IReadOnlyList<ConstructorModel> Constructors)
{
    /// <summary>
    /// Whether the class is sealed: the isolation profiler hooks it, and the factory creates it as itself.
    /// </summary>
    public bool IsSealed { get; init; }

    /// <summary>
    /// Whether the isolation package is referenced: the factory of a class also creates it without running a constructor.
    /// </summary>
    public bool IsIsolated { get; init; }

    /// <summary>
    /// The fields of the methods the isolation profiler hooks, separated by commas, or empty.
    /// </summary>
    public string Hooks { get; init; } = string.Empty;

    /// <summary>
    /// The declarations that let an override call the class's own implementation, one per line.
    /// </summary>
    public IReadOnlyList<string> Originals { get; init; } = [];
}
