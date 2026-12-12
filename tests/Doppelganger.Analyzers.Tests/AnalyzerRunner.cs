using System.Collections.Immutable;
using Doppelganger.Generators;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.Diagnostics;

namespace Doppelganger.Analyzers.Tests;

internal static class AnalyzerRunner
{
    // What Doppelganger.Isolation's build targets write into the test project's assembly: the isolated proxies opt-in
    private const string _isolationOptIn = """[assembly: System.Reflection.AssemblyMetadata("Simulacra.Isolation.Proxies", "true")]""";

    private static readonly ImmutableArray<MetadataReference> _references =
    [
        .. ((string)AppContext.GetData("TRUSTED_PLATFORM_ASSEMBLIES")!)
            .Split(Path.PathSeparator)
            .Where(static path => !path.EndsWith("Simulacra.Isolation.dll", StringComparison.OrdinalIgnoreCase))
            .Select(static path => MetadataReference.CreateFromFile(path)),
        MetadataReference.CreateFromFile(typeof(Mock<>).Assembly.Location),
        MetadataReference.CreateFromFile(typeof(HttpClientMock).Assembly.Location),
        MetadataReference.CreateFromFile(typeof(StaticMock<>).Assembly.Location),
        MetadataReference.CreateFromFile(typeof(Simulacra.Simulacrum).Assembly.Location),
    ];

    /// <summary>
    /// Compiles <paramref name="body"/> as the body of a test method, with a <c>Mock&lt;ICalculator&gt;</c> in scope as <c>mock</c>
    /// and its instance as <c>calculator</c>, and an <c>HttpClientMock</c> as <c>http</c>, and returns the IDs of the analyzer diagnostics.
    /// </summary>
    public static async Task<string[]> RunAsync(string body, string usings = "", string declarations = "")
    {
        var compilation = Compile(body, usings, declarations);
        var errors = compilation.GetDiagnostics().Where(static d => d.Severity == DiagnosticSeverity.Error).ToArray();
        Assert.True(errors.Length == 0, string.Join(Environment.NewLine, errors.Select(static e => e.ToString())));

        var diagnostics = await compilation
            .WithAnalyzers([new MockUsageAnalyzer(), new StaticMockDisposeAnalyzer()])
            .GetAnalyzerDiagnosticsAsync()
            .ConfigureAwait(false);

        return [.. diagnostics.Select(static d => d.Id).Order()];
    }

    /// <summary>
    /// Like <see cref="RunAsync"/>, for code that does not compile: returns the IDs of the analyzer diagnostics only.
    /// </summary>
    public static async Task<string[]> RunWithErrorsAsync(string body, string declarations = "")
    {
        var diagnostics = await Compile(body, string.Empty, declarations)
            .WithAnalyzers([new MockUsageAnalyzer(), new StaticMockDisposeAnalyzer()])
            .GetAnalyzerDiagnosticsAsync()
            .ConfigureAwait(false);

        return [.. diagnostics.Select(static d => d.Id).Order()];
    }

    /// <summary>
    /// Compiles <paramref name="body"/> like <see cref="RunAsync"/>, and returns the IDs of the compiler errors.
    /// </summary>
    public static Task<string[]> CompileErrorsAsync(string body)
        => Task.FromResult<string[]>([.. Compile(body, string.Empty).GetDiagnostics().Where(static d => d.Severity == DiagnosticSeverity.Error).Select(static d => d.Id).Order()]);

    /// <summary>
    /// Compiles <paramref name="source"/>, a whole file, with the generated members, and with Simulacra.Isolation
    /// referenced when <paramref name="isolated"/>, as in a project with Doppelganger.Isolation. Returns the IDs of the
    /// compiler errors and the analyzer diagnostics.
    /// </summary>
    public static async Task<string[]> RunSourceAsync(string source, bool isolated)
    {
        var parseOptions = new CSharpParseOptions(LanguageVersion.Preview)
            .WithFeatures([new("InterceptorsNamespaces", "Doppelganger.Interceptors")]);
        var compilation = CSharpCompilation.Create(
            "Tests",
            isolated ? [CSharpSyntaxTree.ParseText(source, parseOptions), CSharpSyntaxTree.ParseText(_isolationOptIn, parseOptions)] : [CSharpSyntaxTree.ParseText(source, parseOptions)],
            isolated ? _references.Add(MetadataReference.CreateFromFile(typeof(Simulacra.Isolation.SimulacrumHooks).Assembly.Location)) : _references,
            new CSharpCompilationOptions(OutputKind.DynamicallyLinkedLibrary, nullableContextOptions: NullableContextOptions.Enable));

        CSharpGeneratorDriver.Create([new MockMembersGenerator().AsSourceGenerator()], parseOptions: parseOptions)
            .RunGeneratorsAndUpdateCompilation(compilation, out var generated, out _);

        var analyzer = await generated
            .WithAnalyzers([new MockUsageAnalyzer(), new StaticMockDisposeAnalyzer()])
            .GetAnalyzerDiagnosticsAsync()
            .ConfigureAwait(false);

        return [.. generated.GetDiagnostics().Where(static d => d.Severity == DiagnosticSeverity.Error).Concat(analyzer).Select(static d => d.Id).Order()];
    }

    private static CSharpCompilation Compile(string body, string usings, string declarations = "")
    {
        var source = $$"""
            using System;
            using Doppelganger;
            using static Doppelganger.Arguments;
            {{usings}}

            namespace Tests;

            public interface ICalculator
            {
                int Add(int a, int b);
                void Clear();
                bool TryParse(string text, out int value);
                bool Accumulate(ref int total, int value);
                void Dispose(IDisposable target);
                string Name { get; set; }
                int this[int index] { get; set; }
                event EventHandler Changed;
            }

            {{declarations}}

            public static class Usage
            {
                public static void Run(Mock<ICalculator> mock, HttpClientMock http)
                {
                    var calculator = mock.Instance;
                    {{body}}
                }
            }
            """;

        var parseOptions = new CSharpParseOptions(LanguageVersion.Preview)
            .WithFeatures([new("InterceptorsNamespaces", "Doppelganger.Interceptors")]);
        var compilation = CSharpCompilation.Create(
            "Tests",
            [CSharpSyntaxTree.ParseText(source, parseOptions)],
            _references,
            new CSharpCompilationOptions(OutputKind.DynamicallyLinkedLibrary, nullableContextOptions: NullableContextOptions.Enable));

        // The lambdas call generated members, as in a real project
        CSharpGeneratorDriver.Create([new MockMembersGenerator().AsSourceGenerator()], parseOptions: parseOptions)
            .RunGeneratorsAndUpdateCompilation(compilation, out var generated, out _);

        return (CSharpCompilation)generated;
    }
}
