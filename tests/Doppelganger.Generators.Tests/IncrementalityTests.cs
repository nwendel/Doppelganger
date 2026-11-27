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

        [assembly: MockExtensions(typeof(Tests.ShapeExtensions))]

        namespace Tests;

        public class Usage
        {
            public void Run()
            {
                var service = new Mock<IService>();
                var again = new Mock<IService>();
                var list = new Mock<IList<int>>();
                var shape = new Mock<IShape>();
                using var rates = new StaticMock<Rates>();
                using var file = new FileStaticMock();
                using var other = new FileStaticMock();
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

        public interface IShape
        {
            string Name { get; }
        }

        public static class ShapeExtensions
        {
            public static string Describe(this IShape shape) => shape.Name;
        }

        public class Rates
        {
            public static decimal Rate(string currency) => 0;
        }
        """;

    private const string _unrelated = """
        namespace Tests;

        public class Unrelated
        {
            public int Count() => 1;
        }
        """;

    private static readonly string[] _renderSteps = [MockMembersGenerator.SetupMembersStep, MockMembersGenerator.MockClassMembersStep, MockMembersGenerator.ExtensionMembersStep];

    [Theory]
    [InlineData(2, "=> 1;", "=> 2;")]
    [InlineData(0, "var count = 1;", "var count = 2;")]
    public void An_edit_that_changes_no_mocked_type_renders_nothing_again(int file, string text, string edited)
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
    [InlineData(MockMembersGenerator.ExtensionMembersStep, "Tests_IShapeMockExtensions.g.cs", "public static string Describe", "public static string Shout(this IShape shape) => \"\";\n    public static string Describe", "Shout")]
    public void Editing_a_mocked_type_declared_in_the_project_renders_its_members_again(string step, string hintName, string text, string edited, string member)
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

    private static (GeneratorDriver Driver, Compilation Compilation) Run()
    {
        var compilation = GeneratorRunner.CreateCompilation(_usage, isolation: true)
            .AddSyntaxTrees(GeneratorRunner.Parse(_types), GeneratorRunner.Parse(_unrelated));
        var driver = GeneratorRunner.CreateDriver().RunGenerators(compilation, TestContext.Current.CancellationToken);
        return (driver, compilation);
    }

    // Runs the generator again after replacing text in one of the files
    private static (GeneratorDriver Driver, GeneratorRunResult Result) Edit(GeneratorDriver driver, Compilation compilation, int file, string text, string edited)
    {
        var tree = compilation.SyntaxTrees.ElementAt(file);
        var source = tree.ToString();
        Assert.Contains(text, source, StringComparison.Ordinal);
        var next = driver.RunGenerators(compilation.ReplaceSyntaxTree(tree, GeneratorRunner.Parse(source.Replace(text, edited, StringComparison.Ordinal))), TestContext.Current.CancellationToken);
        return (next, next.GetRunResult().Results.Single());
    }

    private static Dictionary<string, string> GetSources(GeneratorRunResult result)
        => result.GeneratedSources.ToDictionary(static s => s.HintName, static s => s.SourceText.ToString());
}
