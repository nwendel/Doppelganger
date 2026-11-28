namespace Doppelganger.Generators;

// Models are records compared by value, so a source is only rendered again when its model changes
internal sealed record SourceModel(string HintName, string Template, object Model)
{
    public GeneratedSource Render() => new(HintName, Templates.Templates.Render(Template, Model));
}
