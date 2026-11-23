using System.Collections.Concurrent;
using Scriban;
using Scriban.Runtime;

namespace Doppelganger.Generators.Templates;

/// <summary>
/// Renders the Scriban templates embedded in this assembly. Each template is parsed once.
/// </summary>
internal static class Templates
{
    private static readonly ConcurrentDictionary<string, Template> _templates = new(StringComparer.Ordinal);

    /// <summary>
    /// Renders <c>Templates/{name}.scriban</c> with the public properties of <paramref name="model"/>, in snake_case.
    /// </summary>
    public static string Render(string name, object model)
    {
        var globals = new ScriptObject();
        globals.Import(model, renamer: StandardMemberRenamer.Default);

        // Scriban's defaults guard untrusted templates: 1000 iterations per loop and 1 MB of output, which large
        // interfaces exceed. Hitting either would throw or silently truncate the generated source
        var context = new TemplateContext
        {
            MemberRenamer = StandardMemberRenamer.Default,
            LoopLimit = 0,
            LoopLimitQueryable = 0,
            LimitToString = 0,
            OutputLimit = 0,
        };
        context.PushGlobal(globals);
        return _templates.GetOrAdd(name, Load).Render(context);
    }

    private static Template Load(string name)
    {
        using var stream = typeof(Templates).Assembly.GetManifestResourceStream($"{name}.scriban")
            ?? throw new InvalidOperationException($"The template {name} is not embedded.");
        using var reader = new StreamReader(stream);

        // Generated code has the same line endings whatever the checkout uses
        var template = Template.Parse(reader.ReadToEnd().Replace("\r\n", "\n"), $"{name}.scriban");
        return template.HasErrors
            ? throw new InvalidOperationException($"The template {name} has errors: {string.Join("; ", template.Messages)}")
            : template;
    }
}
