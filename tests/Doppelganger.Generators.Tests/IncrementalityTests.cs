using Microsoft.CodeAnalysis;

namespace Doppelganger.Generators.Tests;

/// <summary>
/// The setup members of a type are rendered once, however often the type is mentioned, and again only when the type
/// changes: an edit elsewhere, as typing makes one, leaves them as they were.
/// </summary>
public class IncrementalityTests
{
    private const string _usage = """
        using System.Collections.Generic;
        using System.IO;
        using Doppelganger;
        using Library;

        namespace Tests;

        public class Usage
        {
            public void Run()
            {
                var service = new Mock<IService>();
                var again = new Mock<IService>();
                var list = new Mock<IList<int>>();
                var shape = new Mock<IShape>();
                shape.SetupExtension(e => e.Describe().Returns("shape"));
                var sequence = new Mock<ISequence<int>>();
                sequence.VerifyExtension(e => e.IsEmpty(), t => t.Once);
                using var rates = new StaticMock<Rates>();
                using var file = new FileStaticMock();
                using var other = new FileStaticMock();
                file.VerifyExtension(e => e.Root, t => t.Once);
                using var clock = new StaticMock<System.DateTime>();
                clock.SetupExtension(e => e.Tomorrow.Returns(default));
                var count = 1;
            }
        }
        """;

    private const string _types = """
        namespace Tests;

        public interface IService
        {
            int Get();
        }


        public class Rates
        {
            public static decimal Rate(string currency) => 0;
        }
        """;

    // Code under test, with two duplicate extension methods no using decides between at first
    private const string _library = """
        namespace Library
        {
            public interface IShape
            {
                string Name { get; }
            }

            public interface ISequence<T>
            {
            }

            public static class ShapeExtensions
            {
                public static string Describe(this IShape shape) => shape.Name;
            }

            public static class SequenceExtensions
            {
                public static bool IsEmpty<T>(this ISequence<T> sequence) => true;
            }

            public static class StaticExtensions
            {
                extension(System.DateTime)
                {
                    public static System.DateTime Tomorrow => default;
                }

                extension(System.IO.File)
                {
                    public static string Root => "";
                }
            }
        }

        namespace Library.First
        {
            public static class Extensions
            {
                public static string Tag(this Library.IShape shape) => "first";
            }
        }

        namespace Library.Second
        {
            public static class Extensions
            {
                public static string Tag(this Library.IShape shape) => "second";
            }
        }
        """;

    private const string _unrelated = """
        namespace Tests;

        public class Unrelated
        {
            public int Count() => 1;
        }
        """;

    private static readonly MetadataReference _libraryReference = GeneratorRunner.CompileLibrary(_library);

    private static readonly string[] _renderSteps = [MockMembersGenerator.SetupMembersStep, MockMembersGenerator.MockClassMembersStep, MockMembersGenerator.ExtensionMembersStep, MockMembersGenerator.StaticExtensionMembersStep];

    [Theory]
    [InlineData(2, "=> 1;", "=> 2;")]
    [InlineData(0, "var count = 1;", "var count = 2;")]
    public void Generate_EditThatChangesNoMockedType_RendersNothingAgain(int file, string text, string edited)
    {
        var (driver, compilation) = Run();

        var result = Edit(driver, compilation, file, text, edited);

        foreach (var name in _renderSteps)
        {
            var steps = result.Result.TrackedSteps[name];
            Assert.NotEmpty(steps);
            Assert.All(steps.SelectMany(static s => s.Outputs), static o => Assert.Contains(o.Reason, new[] { IncrementalStepRunReason.Cached, IncrementalStepRunReason.Unchanged }));
        }

        Assert.Equal(GetSources(driver.GetRunResult().Results.Single()), GetSources(result.Result));
    }

    [Theory]
    [InlineData(MockMembersGenerator.SetupMembersStep, "Tests_IServiceMockMembers.g.cs", "int Get();", "int Get();\n    string Label { get; }", "Label")]
    [InlineData(MockMembersGenerator.SetupMembersStep, "Tests_RatesStaticMembers.g.cs", "public static decimal Rate", "public static int Version => 1;\n    public static decimal Rate", "Version")]
    public void Generate_EditedMockedTypeInProject_RendersItsMembersAgain(string step, string hintName, string text, string edited, string member)
    {
        var (driver, compilation) = Run();
        var before = GetSources(driver.GetRunResult().Results.Single());

        var result = Edit(driver, compilation, 1, text, edited);

        var after = GetSources(result.Result);
        Assert.DoesNotContain(member, before[hintName], StringComparison.Ordinal);
        Assert.Contains(member, after[hintName], StringComparison.Ordinal);

        // Only the changed source is rendered again
        var rendered = result.Result.TrackedSteps[step]
            .SelectMany(static s => s.Outputs)
            .Where(static o => o.Reason is not (IncrementalStepRunReason.Cached or IncrementalStepRunReason.Unchanged))
            .Select(static o => o.Value.GetType().GetProperty("HintName")!.GetValue(o.Value));
        Assert.Equal([hintName], rendered);
        Assert.Equal(before.Where(s => s.Key != hintName), after.Where(s => s.Key != hintName));
    }

    [Fact]
    public void Generate_ChangedReferencedLibrary_RendersChangedReceiversAgain()
    {
        var (driver, compilation) = Run();
        var before = GetSources(driver.GetRunResult().Results.Single());
        var changed = GeneratorRunner.CompileLibrary(_library.Replace("public static string Describe", "public static string Shout(this IShape shape) => \"\";\n        public static string Describe", StringComparison.Ordinal));

        var next = driver.RunGenerators(compilation.ReplaceReference(_libraryReference, changed), TestContext.Current.CancellationToken);

        var result = next.GetRunResult().Results.Single();
        AssertRenderedAgain(result, "Library_IShapeMockExtensions.g.cs", before, "Shout");
    }

    [Fact]
    public void Generate_ChangedReferencedLibrary_RendersChangedStaticExtensionsAgain()
    {
        var (driver, compilation) = Run();
        var before = GetSources(driver.GetRunResult().Results.Single());
        var changed = GeneratorRunner.CompileLibrary(_library.Replace("public static System.DateTime Tomorrow", "public static System.DateTime Yesterday => default;\n            public static System.DateTime Tomorrow", StringComparison.Ordinal));

        var next = driver.RunGenerators(compilation.ReplaceReference(_libraryReference, changed), TestContext.Current.CancellationToken);

        var result = next.GetRunResult().Results.Single();
        AssertRenderedAgain(result, "System_DateTimeStaticExtensions.g.cs", before, "Yesterday", MockMembersGenerator.StaticExtensionMembersStep, "StaticExtensions.g.cs");
    }

    [Fact]
    public void Generate_UsingThatDecidesBetweenDuplicates_RendersTheirReceiverAgain()
    {
        var (driver, compilation) = Run();
        var before = GetSources(driver.GetRunResult().Results.Single());

        var result = Edit(driver, compilation, 0, "using Library;", "using Library;\nusing Library.First;");

        AssertRenderedAgain(result.Result, "Library_IShapeMockExtensions.g.cs", before, "global::Library.First.Extensions.Tag");
    }

    private static void AssertRenderedAgain(GeneratorRunResult result, string hintName, Dictionary<string, string> before, string member, string step = MockMembersGenerator.ExtensionMembersStep, string suffix = "MockExtensions.g.cs")
    {
        var after = GetSources(result);
        Assert.DoesNotContain(member, before[hintName], StringComparison.Ordinal);
        Assert.Contains(member, after[hintName], StringComparison.Ordinal);

        var rendered = result.TrackedSteps[step]
            .SelectMany(static s => s.Outputs)
            .Where(static o => o.Reason is not (IncrementalStepRunReason.Cached or IncrementalStepRunReason.Unchanged))
            .Select(static o => o.Value.GetType().GetProperty("HintName")!.GetValue(o.Value));
        Assert.Equal([hintName], rendered);
        Assert.Equal(before.Where(s => s.Key != hintName && s.Key.EndsWith(suffix, StringComparison.Ordinal)), after.Where(s => s.Key != hintName && s.Key.EndsWith(suffix, StringComparison.Ordinal)));
    }

    private static (GeneratorDriver Driver, Compilation Compilation) Run()
    {
        var compilation = GeneratorRunner.CreateCompilation(_usage, isolation: true, _libraryReference)
            .AddSyntaxTrees(GeneratorRunner.Parse(_types), GeneratorRunner.Parse(_unrelated));
        var driver = GeneratorRunner.CreateDriver().RunGenerators(compilation, TestContext.Current.CancellationToken);
        return (driver, compilation);
    }

    private static (GeneratorDriver Driver, GeneratorRunResult Result) Edit(GeneratorDriver driver, Compilation compilation, int file, string text, string edited)
    {
        var tree = compilation.SyntaxTrees.Where(static t => t != GeneratorRunner.IsolationOptIn).ElementAt(file);
        var source = tree.ToString();
        Assert.Contains(text, source, StringComparison.Ordinal);
        var next = driver.RunGenerators(compilation.ReplaceSyntaxTree(tree, GeneratorRunner.Parse(source.Replace(text, edited, StringComparison.Ordinal))), TestContext.Current.CancellationToken);
        return (next, next.GetRunResult().Results.Single());
    }

    private static Dictionary<string, string> GetSources(GeneratorRunResult result)
        => result.GeneratedSources.ToDictionary(static s => s.HintName, static s => s.SourceText.ToString());
}
