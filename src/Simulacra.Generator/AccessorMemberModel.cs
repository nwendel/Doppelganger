namespace Simulacra.Generator;

/// <summary>
/// An explicitly implemented property, indexer or event. <paramref name="Kind"/> is property or event, and
/// <paramref name="Attributes"/> are the attributes to repeat on it, each followed by a space.
/// </summary>
internal sealed record AccessorMemberModel(string Kind, string Attributes, string Type, string Interface, string Name, IReadOnlyList<AccessorModel> Accessors);
