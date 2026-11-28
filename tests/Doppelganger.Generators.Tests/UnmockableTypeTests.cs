using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Simulacra.Generators;

namespace Doppelganger.Generators.Tests;

/// <summary>
/// A type that can't be mocked is reported once, by the Simulacra generator, at the <c>new Mock&lt;T&gt;()</c> creation:
/// the constructor is marked <c>[SimulacrumGenerator]</c>, so Simulacra sees it, and Doppelganger adds no diagnostic of its own.
/// </summary>
public class UnmockableTypeTests
{
    [Theory]
    [InlineData("new Mock<SealedService>()", "it is a sealed class")]
    [InlineData("new Mock<SealedService>(MockBehavior.Strict)", "it is a sealed class")]
    [InlineData("new Mock<Person>()", "it is a record")]
    public void Generate_UnmockableType_IsReportedOnceAtTheCall(string call, string reason)
    {
        var (diagnostics, generated) = Run($$"""
            using Doppelganger;

            namespace Tests;

            public class Service { public virtual int Count() => 0; }
            public sealed class SealedService { }
            public record Person(string Name);

            public static class Usage
            {
                public static void Create() => _ = {{call}};
            }
            """);

        var diagnostic = Assert.Single(diagnostics);
        Assert.Equal("SIMULACRA003", diagnostic.Id);
        Assert.Contains(reason, diagnostic.GetMessage(System.Globalization.CultureInfo.InvariantCulture), StringComparison.Ordinal);
        Assert.Equal(call, diagnostic.Location.SourceTree!.ToString().Substring(diagnostic.Location.SourceSpan.Start, diagnostic.Location.SourceSpan.Length));
        Assert.Empty(generated);
    }

    [Fact]
    public void Generate_InterfacesAndDelegates_ReportNothing()
    {
        var (diagnostics, generated) = Run("""
            using System;
            using Doppelganger;

            namespace Tests;

            public interface IService { int Count(); }

            public static class Usage
            {
                public static void Create()
                {
                    _ = new Mock<IService>();
                    Mock<Func<int, string>> func = new();
                }

                [Simulacra.SimulacrumGenerator]
                public static Mock<T> Generic<T>() where T : class => new();
            }
            """);

        Assert.Empty(diagnostics);
        Assert.NotEmpty(generated);
    }

    [Fact]
    public void Generate_UnmarkedGenericHelper_IsReportedAtItsCreation()
    {
        var (diagnostics, _) = Run("""
            using Doppelganger;

            namespace Tests;

            public interface IService { int Count(); }

            public static class Helpers
            {
                public static Mock<T> MockOf<T>() where T : class => new Mock<T>();
            }

            public static class Usage
            {
                public static void Create() => Helpers.MockOf<IService>();
            }
            """);

        var diagnostic = Assert.Single(diagnostics);
        Assert.Equal("SIMULACRA004", diagnostic.Id);
        Assert.Contains("mark 'Helpers.MockOf<T>()' with [SimulacrumGenerator]", diagnostic.GetMessage(System.Globalization.CultureInfo.InvariantCulture), StringComparison.Ordinal);
        Assert.Equal("new Mock<T>()", diagnostic.Location.SourceTree!.ToString().Substring(diagnostic.Location.SourceSpan.Start, diagnostic.Location.SourceSpan.Length));
    }

    [Fact]
    public void Generate_MarkedGenericHelper_GetsSimulacraAndChecksAtItsCallers()
    {
        var (diagnostics, generated) = Run("""
            using Doppelganger;
            using Simulacra;

            namespace Tests;

            public interface IService { int Count(); }
            public sealed class Service { }

            public static class Helpers
            {
                [SimulacrumGenerator]
                public static Mock<T> MockOf<T>() where T : class => new Mock<T>();
            }

            public static class Usage
            {
                public static void Create()
                {
                    Helpers.MockOf<IService>();
                    Helpers.MockOf<Service>();
                }
            }
            """);

        var diagnostic = Assert.Single(diagnostics);
        Assert.Equal("SIMULACRA003", diagnostic.Id);
        Assert.Equal("Helpers.MockOf<Service>()", diagnostic.Location.SourceTree!.ToString().Substring(diagnostic.Location.SourceSpan.Start, diagnostic.Location.SourceSpan.Length));
        Assert.Contains(generated, static path => path.EndsWith("IServiceSimulacrum.g.cs", StringComparison.Ordinal));
    }

    private static (IReadOnlyList<Diagnostic> Diagnostics, IReadOnlyList<string> Generated) Run(string source)
    {
        var parseOptions = new CSharpParseOptions(LanguageVersion.Preview).WithFeatures([new("InterceptorsNamespaces", "Doppelganger.Interceptors")]);
        var compilation = CSharpCompilation.Create(
            "Tests",
            [CSharpSyntaxTree.ParseText(source, parseOptions)],
            [
                .. ((string)AppContext.GetData("TRUSTED_PLATFORM_ASSEMBLIES")!).Split(Path.PathSeparator)
                    .Where(static path => !path.EndsWith("Simulacra.Isolation.dll", StringComparison.OrdinalIgnoreCase) && !path.EndsWith("Doppelganger.Isolation.dll", StringComparison.OrdinalIgnoreCase))
                    .Select(static path => MetadataReference.CreateFromFile(path)),
                MetadataReference.CreateFromFile(typeof(Mock<>).Assembly.Location),
                MetadataReference.CreateFromFile(typeof(Simulacra.Simulacrum).Assembly.Location),
            ],
            new CSharpCompilationOptions(OutputKind.DynamicallyLinkedLibrary, nullableContextOptions: NullableContextOptions.Enable));

        var driver = CSharpGeneratorDriver.Create([new SimulacraGenerator().AsSourceGenerator(), new MockMembersGenerator().AsSourceGenerator()], parseOptions: parseOptions)
            .RunGeneratorsAndUpdateCompilation(compilation, out _, out var diagnostics);

        return ([.. diagnostics], [.. driver.GetRunResult().GeneratedTrees.Where(static t => !t.FilePath.EndsWith("SimulacraRegistration.g.cs", StringComparison.Ordinal)).Select(static t => t.FilePath)]);
    }
}
