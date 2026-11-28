namespace Simulacra.Generators;

// Model for Templates/Simulacrum.scriban
internal sealed record SimulacrumClassModel(string Version, string ClassName, string Bases, IReadOnlyList<FieldModel> Fields, IReadOnlyList<object> Members, bool IsClass, IReadOnlyList<ConstructorModel> Constructors)
{
    // Hooked by the profiler; the factory creates it as itself
    public bool IsSealed { get; init; }

    // The factory can also create it without running a constructor
    public bool IsIsolated { get; init; }

    // Comma separated, or empty
    public string Hooks { get; init; } = string.Empty;

    public IReadOnlyList<string> Originals { get; init; } = [];
}
