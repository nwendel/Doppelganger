namespace Simulacra.Generators;

/// <summary>
/// An explicitly implemented property, indexer or event, or an override of one. <paramref name="Kind"/> is property or
/// event, and <paramref name="Attributes"/> are the attributes to repeat on it, each followed by a space.
/// </summary>
internal sealed record AccessorMemberModel(string Kind, string Attributes, string Type, string Interface, string Name, IReadOnlyList<AccessorModel> Accessors)
{
    /// <summary>
    /// The modifiers of an override, such as <c>public override </c>, or empty for an explicit implementation.
    /// </summary>
    public string Modifiers { get; init; } = string.Empty;
}
