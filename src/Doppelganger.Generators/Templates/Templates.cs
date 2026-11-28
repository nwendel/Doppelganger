using System.Collections.Concurrent;
using Scriban;
using Scriban.Runtime;

namespace Doppelganger.Generators.Templates;

internal static class Templates
{
    private static readonly ConcurrentDictionary<string, Template> _templates = new(StringComparer.Ordinal);

    public static string Render(string name, object model)
    {
        var globals = new ScriptObject();
        globals.Import(model, renamer: StandardMemberRenamer.Default);

        // Scriban's defaults (1000 iterations per loop, 1 MB output) are too small for large interfaces and would throw
        // or truncate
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

        // Same line endings regardless of checkout
        var template = Template.Parse(reader.ReadToEnd().Replace("\r\n", "\n"), $"{name}.scriban");
        return template.HasErrors
            ? throw new InvalidOperationException($"The template {name} has errors: {string.Join("; ", template.Messages)}")
            : template;
    }
}
