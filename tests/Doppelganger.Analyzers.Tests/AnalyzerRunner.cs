using System.Collections.Immutable;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Doppelganger.Generator;
using Microsoft.CodeAnalysis.Diagnostics;

namespace Doppelganger.Analyzers.Tests;

internal static class AnalyzerRunner
{
    private static readonly ImmutableArray<MetadataReference> _references =
    [
        .. ((string)AppContext.GetData("TRUSTED_PLATFORM_ASSEMBLIES")!)
            .Split(Path.PathSeparator)
            .Select(static path => MetadataReference.CreateFromFile(path)),
        MetadataReference.CreateFromFile(typeof(Mock).Assembly.Location),
        MetadataReference.CreateFromFile(typeof(Simulacra.Simulacrum).Assembly.Location),
    ];

    /// <summary>
    /// Compiles <paramref name="body"/> as the body of a test method, with a <c>Mock&lt;ICalculator&gt;</c> in scope as <c>mock</c>
    /// and its instance as <c>calculator</c>, and returns the IDs of the analyzer diagnostics.
    /// </summary>
    public static async Task<string[]> RunAsync(string body, string usings = "")
    {
        var compilation = Compile(body, usings);
        var errors = compilation.GetDiagnostics().Where(static d => d.Severity == DiagnosticSeverity.Error).ToArray();
        Assert.True(errors.Length == 0, string.Join(Environment.NewLine, errors.Select(static e => e.ToString())));

        var diagnostics = await compilation
            .WithAnalyzers([new MockUsageAnalyzer()])
            .GetAnalyzerDiagnosticsAsync();

        return [.. diagnostics.Select(static d => d.Id).Order()];
    }

    /// <summary>
    /// Compiles <paramref name="body"/> like <see cref="RunAsync"/>, and returns the IDs of the compiler errors.
    /// </summary>
    public static Task<string[]> CompileErrorsAsync(string body)
        => Task.FromResult<string[]>([.. Compile(body, string.Empty).GetDiagnostics().Where(static d => d.Severity == DiagnosticSeverity.Error).Select(static d => d.Id).Order()]);

    private static CSharpCompilation Compile(string body, string usings)
    {
        var source = $$"""
            using System;
            using Doppelganger;
            {{usings}}

            namespace Tests;

            public interface ICalculator
            {
                int Add(int a, int b);
                void Clear();
                bool TryParse(string text, out int value);
                void Dispose(IDisposable target);
                string Name { get; set; }
                int this[int index] { get; set; }
                event EventHandler Changed;
            }

            public static class Usage
            {
                public static void Run(Mock<ICalculator> mock)
                {
                    var calculator = mock.Instance;
                    {{body}}
                }
            }
            """;

        var parseOptions = new CSharpParseOptions(LanguageVersion.Preview);
        var compilation = CSharpCompilation.Create(
            "Tests",
            [CSharpSyntaxTree.ParseText(source, parseOptions)],
            _references,
            new CSharpCompilationOptions(OutputKind.DynamicallyLinkedLibrary, nullableContextOptions: NullableContextOptions.Enable));

        // The generated members are what the lambdas call, as in a project that uses Doppelganger
        CSharpGeneratorDriver.Create([new MockMembersGenerator().AsSourceGenerator()], parseOptions: parseOptions)
            .RunGeneratorsAndUpdateCompilation(compilation, out var generated, out _);

        return (CSharpCompilation)generated;
    }
}
