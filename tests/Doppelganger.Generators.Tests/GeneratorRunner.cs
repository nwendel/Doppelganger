using System.Collections.Immutable;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;

namespace Doppelganger.Generators.Tests;

internal static class GeneratorRunner
{
    private static readonly CSharpParseOptions _parseOptions = new CSharpParseOptions(LanguageVersion.Preview)
        .WithFeatures([new("InterceptorsNamespaces", "Doppelganger.Interceptors")]);

    private static readonly ImmutableArray<MetadataReference> _references =
    [
        .. ((string)AppContext.GetData("TRUSTED_PLATFORM_ASSEMBLIES")!)
            .Split(Path.PathSeparator)
            .Where(static path => !path.EndsWith("Simulacra.Isolation.dll", StringComparison.OrdinalIgnoreCase)
                && !path.EndsWith("Doppelganger.Isolation.dll", StringComparison.OrdinalIgnoreCase))
            .Select(static path => MetadataReference.CreateFromFile(path)),
        MetadataReference.CreateFromFile(typeof(Mock<>).Assembly.Location),
        MetadataReference.CreateFromFile(typeof(Simulacra.Simulacrum).Assembly.Location),
    ];

    // What the Doppelganger.Isolation package brings: its own assembly, with StaticMock<T>, and Simulacra.Isolation
    private static readonly ImmutableArray<MetadataReference> _isolationReferences =
    [
        MetadataReference.CreateFromFile(typeof(StaticMock<>).Assembly.Location),
        MetadataReference.CreateFromFile(typeof(Simulacra.Isolation.SimulacrumHooks).Assembly.Location),
    ];

    /// <summary>
    /// Runs the generator like <see cref="Run"/>, for a project that references Doppelganger.Isolation.
    /// </summary>
    public static GeneratorDriver RunIsolated(string source) => RunWith(source, isolation: true);

    /// <summary>
    /// Runs the generator over <paramref name="source"/>, asserts the output compiles, and returns the driver for snapshots.
    /// </summary>
    public static GeneratorDriver Run(string source) => RunWith(source, isolation: false);

    private static GeneratorDriver RunWith(string source, bool isolation)
    {
        // The interceptors' InterceptsLocation data holds a checksum of the source text and a character offset, so the
        // snapshots depend on its line endings. A raw string literal takes them from the test file as checked out (CRLF
        // with core.autocrlf on Windows, LF elsewhere), so normalize them to keep the snapshots the same everywhere
        source = source.ReplaceLineEndings("\n");

        var compilation = CSharpCompilation.Create(
            "Tests",
            [CSharpSyntaxTree.ParseText(source, _parseOptions)],
            isolation ? _references.AddRange(_isolationReferences) : _references,
            new CSharpCompilationOptions(OutputKind.DynamicallyLinkedLibrary, nullableContextOptions: NullableContextOptions.Enable));

        var driver = CSharpGeneratorDriver.Create([new MockMembersGenerator().AsSourceGenerator()], parseOptions: _parseOptions)
            .RunGeneratorsAndUpdateCompilation(compilation, out var output, out var generatorDiagnostics);

        var problems = generatorDiagnostics
            .Concat(output.GetDiagnostics())
            .Where(static d => d.Severity >= DiagnosticSeverity.Warning)
            .ToArray();
        Assert.True(problems.Length == 0, string.Join(Environment.NewLine, problems.Select(static d => d.ToString())));

        return driver;
    }

    /// <summary>
    /// Runs the generator like <see cref="Run"/> and returns the generated sources by file name.
    /// </summary>
    public static IReadOnlyDictionary<string, string> RunSources(string source)
        => Run(source).GetRunResult().GeneratedTrees.ToDictionary(static t => Path.GetFileName(t.FilePath), static t => t.ToString());
}
