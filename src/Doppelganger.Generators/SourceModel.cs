namespace Doppelganger.Generators;

/// <summary>
/// A source still to be rendered: its hint name and the model <c>Templates/{Template}.scriban</c> renders. Models are
/// records of strings and <see cref="EquatableList{T}"/>s, compared by value, so the incremental pipeline renders a
/// source again only when its model changes, and once however often the type is mentioned.
/// </summary>
internal sealed record SourceModel(string HintName, string Template, object Model)
{
    public GeneratedSource Render() => new(HintName, Templates.Templates.Render(Template, Model));
}
