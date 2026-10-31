namespace Simulacra.Generator;

/// <summary>
/// The model <c>Templates/Simulacrum.scriban</c> renders. Scriban reads the properties in snake_case.
/// </summary>
internal sealed record SimulacrumClassModel(string Version, string ClassName, string Bases, IReadOnlyList<FieldModel> Fields, IReadOnlyList<object> Members);
