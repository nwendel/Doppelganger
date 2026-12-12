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

    // What Doppelganger.Isolation brings: StaticMock<T> and Simulacra.Isolation
    private static readonly ImmutableArray<MetadataReference> _isolationReferences =
    [
        MetadataReference.CreateFromFile(typeof(StaticMock<>).Assembly.Location),
        MetadataReference.CreateFromFile(typeof(Simulacra.Isolation.SimulacrumHooks).Assembly.Location),
    ];

    /// <summary>
    /// What Doppelganger.Isolation's build targets write into the test project's assembly: the isolated proxies opt-in.
    /// </summary>
    public static SyntaxTree IsolationOptIn { get; } = CSharpSyntaxTree.ParseText("""[assembly: System.Reflection.AssemblyMetadata("Simulacra.Isolation.Proxies", "true")]""", _parseOptions, "IsolationOptIn.cs");

    /// <summary>
    /// Runs the generator like <see cref="Run(string)"/>, for a project that references Doppelganger.Isolation and any
    /// further <paramref name="references"/>.
    /// </summary>
    public static GeneratorDriver RunIsolated(string source, params MetadataReference[] references)
        => RunIsolated(source, out _, references);

    /// <summary>
    /// Runs the generator like <see cref="RunIsolated(string, MetadataReference[])"/>, and returns the compilation with
    /// the generated sources as <paramref name="output"/>.
    /// </summary>
    public static GeneratorDriver RunIsolated(string source, out Compilation output, params MetadataReference[] references)
        => Run(CreateCompilation(source, isolation: true, references), out output);

    /// <summary>
    /// Runs the generator over <paramref name="source"/>, asserts the output compiles, and returns the driver for snapshots.
    /// </summary>
    public static GeneratorDriver Run(string source) => Run(CreateCompilation(source, isolation: false), out _);

    /// <summary>
    /// The test compilation of <paramref name="source"/>, with or without Doppelganger.Isolation, and any further
    /// <paramref name="references"/>.
    /// </summary>
    public static CSharpCompilation CreateCompilation(string source, bool isolation, params MetadataReference[] references)
        => CSharpCompilation.Create(
            "Tests",
            isolation ? [Parse(source), IsolationOptIn] : [Parse(source)],
            (isolation ? _references.AddRange(_isolationReferences) : _references).AddRange(references),
            new CSharpCompilationOptions(OutputKind.DynamicallyLinkedLibrary, nullableContextOptions: NullableContextOptions.Enable));

    /// <summary>
    /// Parses <paramref name="source"/> as the test compilations do.
    /// </summary>
    public static SyntaxTree Parse(string source)
    {
        // InterceptsLocation holds a checksum and offset, so the snapshots depend on line endings. Raw strings take
        // them from the checkout (CRLF with autocrlf on Windows), so normalize.
        return CSharpSyntaxTree.ParseText(source.ReplaceLineEndings("\n"), _parseOptions);
    }

    /// <summary>
    /// A driver for the generator, tracking its steps.
    /// </summary>
    public static GeneratorDriver CreateDriver()
        => CSharpGeneratorDriver.Create([new MockMembersGenerator().AsSourceGenerator()], parseOptions: _parseOptions, driverOptions: new GeneratorDriverOptions(IncrementalGeneratorOutputKind.None, trackIncrementalGeneratorSteps: true));

    /// <summary>
    /// A library of <paramref name="source"/>, compiled and referenced as the code under test would be, with any further
    /// <paramref name="references"/>.
    /// </summary>
    public static PortableExecutableReference CompileLibrary(string source, string name = "Library", params MetadataReference[] references)
    {
        var compilation = CSharpCompilation.Create(
            name,
            [Parse(source)],
            _references.AddRange(references),
            new CSharpCompilationOptions(OutputKind.DynamicallyLinkedLibrary));
        using var stream = new MemoryStream();
        var emitted = compilation.Emit(stream, cancellationToken: TestContext.Current.CancellationToken);
        Assert.True(emitted.Success, string.Join(Environment.NewLine, emitted.Diagnostics));
        stream.Position = 0;
        return MetadataReference.CreateFromStream(stream);
    }

    /// <summary>
    /// Runs the generator over <paramref name="compilation"/>, asserts the output compiles, and returns the driver and,
    /// as <paramref name="output"/>, the compilation with the generated sources.
    /// </summary>
    public static GeneratorDriver Run(Compilation compilation, out Compilation output)
    {
        var driver = CreateDriver().RunGeneratorsAndUpdateCompilation(compilation, out output, out var generatorDiagnostics);

        var problems = generatorDiagnostics
            .Concat(output.GetDiagnostics())
            .Where(static d => d.Severity >= DiagnosticSeverity.Warning)
            .ToArray();
        Assert.True(problems.Length == 0, string.Join(Environment.NewLine, problems.Select(static d => d.ToString())));

        return driver;
    }

    /// <summary>
    /// Runs the generator like <see cref="Run(string)"/> and returns the generated sources by file name.
    /// </summary>
    public static IReadOnlyDictionary<string, string> RunSources(string source) => GetSources(Run(source));

    /// <summary>
    /// Runs the generator like <see cref="RunIsolated(string, MetadataReference[])"/> and returns the generated sources by file name.
    /// </summary>
    public static IReadOnlyDictionary<string, string> RunIsolatedSources(string source, params MetadataReference[] references)
        => GetSources(RunIsolated(source, references));

    /// <summary>
    /// The generated sources of a run by file name.
    /// </summary>
    public static Dictionary<string, string> GetSources(GeneratorDriver driver)
        => driver.GetRunResult().GeneratedTrees.ToDictionary(static t => Path.GetFileName(t.FilePath), static t => t.ToString());
}
