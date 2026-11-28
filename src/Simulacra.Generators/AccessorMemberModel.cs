namespace Simulacra.Generators;

// Attributes are repeated on the member, each followed by a space
internal sealed record AccessorMemberModel(string Kind, string Attributes, string Type, string Interface, string Name, IReadOnlyList<AccessorModel> Accessors)
{
    // "public override " or empty for an explicit implementation
    public string Modifiers { get; init; } = string.Empty;
}
