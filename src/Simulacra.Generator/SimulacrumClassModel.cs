namespace Simulacra.Generator;

/// <summary>
/// The model <c>Templates/Simulacrum.scriban</c> renders. Scriban reads the properties in snake_case. For a class,
/// <paramref name="Bases"/> is the class, and <paramref name="Constructors"/> has one item per base constructor.
/// </summary>
internal sealed record SimulacrumClassModel(string Version, string ClassName, string Bases, IReadOnlyList<FieldModel> Fields, IReadOnlyList<object> Members, bool IsClass, IReadOnlyList<ConstructorModel> Constructors);
