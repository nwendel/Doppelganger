using System.Globalization;
using Microsoft.CodeAnalysis;

namespace Doppelganger.Generators.Tests;

/// <summary>
/// The mock classes generated for static classes, such as <c>System.IO.FileStaticMock</c>: up front for every static
/// class of the references the project can see, with setup members only for those it uses.
/// </summary>
public class StaticClassMockTests
{
    private const string _referenced = MockMembersGenerator.ReferencedStaticClassMocksHintName;

    [Fact]
    public void Generate_FrameworkStaticClass_GetsMockClassAndSetupMembersOnlyWhenUsed()
    {
        var sources = GeneratorRunner.RunIsolatedSources("""
            using Doppelganger;
            using static Doppelganger.Arguments;

            namespace Tests;

            public class Usage
            {
                public void Run()
                {
                    using var file = new System.IO.FileStaticMock();
                    file.Setup(s => s.ReadAllText(Any<string>()).Returns("text"));
                    file.Verify(s => s.Exists("a.txt"), t => t.Once);
                }
            }
            """);

        var shells = sources[_referenced];
        Assert.Contains("namespace System.IO\n{", shells, StringComparison.Ordinal);
        Assert.Contains("internal sealed partial class FileStaticMock ", shells, StringComparison.Ordinal);
        Assert.Contains("internal sealed partial class PathStaticMock ", shells, StringComparison.Ordinal);
        Assert.Contains("internal sealed partial class MathStaticMock ", shells, StringComparison.Ordinal);

        Assert.Contains("System.IO.FileStaticMock.Members.g.cs", sources.Keys);
        Assert.DoesNotContain("System.IO.PathStaticMock.Members.g.cs", sources.Keys);
        Assert.DoesNotContain("System.MathStaticMock.Members.g.cs", sources.Keys);
        Assert.Contains("ReadAllText(string path)", sources["System.IO.FileStaticMock.Members.g.cs"], StringComparison.Ordinal);

        // The setup member calls are intercepted, and the mocked type registered
        Assert.Contains("this global::System.IO.FileStaticMock.Members __members", sources["DoppelgangerInterceptors.g.cs"], StringComparison.Ordinal);
        Assert.Contains("StaticMockSupport.Register(typeof(global::System.IO.File));", sources["DoppelgangerStaticMocks.g.cs"], StringComparison.Ordinal);
    }

    [Fact]
    public void Generate_MockClassNamedThroughUsing_GetsSetupMembers()
    {
        var sources = GeneratorRunner.RunIsolatedSources("""
            using System.IO;

            namespace Tests;

            public class Usage
            {
                private readonly PathStaticMock _path = new();
            }
            """);

        Assert.Contains("System.IO.PathStaticMock.Members.g.cs", sources.Keys);
        Assert.DoesNotContain("System.IO.FileStaticMock.Members.g.cs", sources.Keys);
    }

    [Fact]
    public void Generate_StaticDynamicParameter_RecordsWithObjectDefault()
    {
        var library = GeneratorRunner.CompileLibrary("""
            namespace Library;

            public static class Format
            {
                public static string Describe(dynamic value) => "";
                public static bool TryGet(int key, out dynamic value) { value = key; return true; }
                public static void Swap(ref dynamic value) { }
                public static string Read(in dynamic value) => "";
            }
            """);

        var sources = GeneratorRunner.RunIsolatedSources(
            """
            namespace Tests;

            public class Usage
            {
                public void Run()
                {
                    using var format = new Library.FormatStaticMock();
                    format.Setup(s => s.Describe(1).Returns("a"));
                }
            }
            """,
            library);

        // A dynamic argument would bind the recorded call at run time, which runs the real static
        var members = sources["Library.FormatStaticMock.Members.g.cs"];
        Assert.Contains("Format.Describe(default(object)!)", members, StringComparison.Ordinal);
        Assert.Contains("Format.TryGet(default(int)!, out object _)", members, StringComparison.Ordinal);
        Assert.Contains("object __0 = default!; global::Library.Format.Swap(ref __0)", members, StringComparison.Ordinal);
        Assert.Contains("object __0 = default!; global::Library.Format.Read(in __0)", members, StringComparison.Ordinal);
        Assert.DoesNotContain("default(dynamic)", members, StringComparison.Ordinal);
    }

    [Fact]
    public void Generate_InstanceDynamicParameter_RecordsWithObjectDefault()
    {
        var sources = GeneratorRunner.RunSources("""
            using Doppelganger;

            namespace Tests;

            public interface IService
            {
                string Describe(dynamic value);
                string this[dynamic key] { get; set; }
            }

            public class Usage
            {
                private readonly Mock<IService> _service = new();
            }
            """);

        var members = sources["Tests_IServiceMockMembers.g.cs"];
        Assert.Contains("x.Describe(default(object)!)", members, StringComparison.Ordinal);
        Assert.Contains("x[default(object)!]", members, StringComparison.Ordinal);
        Assert.DoesNotContain("default(dynamic)", members, StringComparison.Ordinal);
    }

    [Fact]
    public void Generate_ProjectsOwnStaticClasses_GetNoMockClass()
    {
        // A test data helper isn't code under test
        var compilation = GeneratorRunner.CreateCompilation(
            """
            namespace Tests;

            public static class TestData
            {
                public static int Load() => 0;
            }

            public class Usage
            {
                public void Run()
                {
                    using var data = new TestDataStaticMock();
                    data.Setup(s => s.Load().Returns(1));
                }
            }
            """,
            isolation: true);

        var driver = GeneratorRunner.CreateDriver().RunGeneratorsAndUpdateCompilation(compilation, out var output, out _, TestContext.Current.CancellationToken);

        Assert.DoesNotContain("class TestDataStaticMock ", GeneratorRunner.GetSources(driver)[_referenced], StringComparison.Ordinal);
        Assert.Null(output.GetTypeByMetadataName("Tests.TestDataStaticMock"));
        Assert.Contains(output.GetDiagnostics(TestContext.Current.CancellationToken), static d => d.Id == "CS0246" && d.GetMessage(CultureInfo.InvariantCulture).Contains("TestDataStaticMock", StringComparison.Ordinal));
    }

    [Fact]
    public void Generate_StaticClassesHiddenFromIntelliSense_GetNoMockClass()
    {
        var library = GeneratorRunner.CompileLibrary("""
            using System.ComponentModel;

            namespace Tests;

            [EditorBrowsable(EditorBrowsableState.Never)]
            public static class Plumbing { public static int Load() => 0; }

            [EditorBrowsable(EditorBrowsableState.Advanced)]
            public static class Advanced { public static int Load() => 0; }
            """);
        var shells = GeneratorRunner.RunIsolatedSources("namespace Other;", library)[_referenced];

        Assert.DoesNotContain("class PlumbingStaticMock ", shells, StringComparison.Ordinal);
        Assert.Contains("class AdvancedStaticMock ", shells, StringComparison.Ordinal);

        // Doppelganger's own plumbing, such as Doppelganger.Generated.MockSupport, is hidden
        Assert.DoesNotContain("namespace Doppelganger.Generated", shells, StringComparison.Ordinal);
        Assert.DoesNotContain("SupportStaticMock ", shells, StringComparison.Ordinal);
    }

    [Fact]
    public void Generate_StaticClassesWithoutOwnStatics_GetNoMockClass()
    {
        var library = GeneratorRunner.CompileLibrary(_ownlessClasses);
        var shells = GeneratorRunner.RunIsolatedSources("namespace Other;", library)[_referenced];

        Assert.Contains("namespace Tests\n{", shells, StringComparison.Ordinal);
        Assert.Contains("class HasStaticsStaticMock ", shells, StringComparison.Ordinal);
        foreach (var name in new[] { "Classic", "Blocks", "Constants", "Empty", "Preview", "Generic", "Outer", "Inner", "Internal" })
        {
            Assert.DoesNotContain($"class {name}StaticMock ", shells, StringComparison.Ordinal);
        }
    }

    [Fact]
    public void Generate_MockClassNameTakenByTheProject_IsSkipped()
    {
        var library = GeneratorRunner.CompileLibrary("""
            namespace Tests;

            public static class Settings { public static int Load() => 0; }
            public static class Clock { public static int Now() => 0; }
            public static class Once { public static int Load() => 0; }
            """);

        var sources = GeneratorRunner.RunIsolatedSources(
            """
            namespace Tests;

            public class SettingsStaticMock
            {
            }

            public static class Clock
            {
                public static int Now() => 1;
            }

            public class Usage
            {
                private readonly SettingsStaticMock _settings = new();
            }
            """,
            library);

        var shells = sources[_referenced];
        Assert.Contains("class OnceStaticMock ", shells, StringComparison.Ordinal);
        Assert.DoesNotContain("class SettingsStaticMock ", shells, StringComparison.Ordinal);
        Assert.DoesNotContain("class ClockStaticMock ", shells, StringComparison.Ordinal);
        Assert.DoesNotContain(sources.Keys, static k => k.StartsWith("Tests.", StringComparison.Ordinal));
    }

    [Fact]
    public void Generate_MockClassNameTakenOrDeclaredTwiceInReferences_IsSkipped()
    {
        var first = GeneratorRunner.CompileLibrary(
            """
            namespace Tests;

            public static class Taken { public static int Load() => 0; }
            public class TakenStaticMock { }
            public static class Twice { public static int Load() => 0; }
            public static class Once { public static int Load() => 0; }
            """,
            "First");
        var second = GeneratorRunner.CompileLibrary(
            """
            namespace Tests;

            public static class Twice { public static int Load() => 0; }
            """,
            "Second");

        var shells = GeneratorRunner.RunIsolatedSources("namespace Other;", first, second)[_referenced];

        Assert.Contains("class OnceStaticMock ", shells, StringComparison.Ordinal);
        Assert.DoesNotContain("class TakenStaticMock ", shells, StringComparison.Ordinal);
        Assert.DoesNotContain("class TwiceStaticMock ", shells, StringComparison.Ordinal);
    }

    [Fact]
    public void Generate_WithoutIsolationPackage_GeneratesNothing()
    {
        var sources = GeneratorRunner.RunSources("""
            namespace Tests;

            public static class Settings
            {
                public static int Load() => 0;
            }
            """);

        Assert.Empty(sources);
    }

    [Fact]
    public void Generate_UnrelatedEdit_DoesNotRegenerateReferencedMockClasses()
    {
        var compilation = GeneratorRunner.CreateCompilation(
            """
            namespace Tests;

            public class Usage
            {
                public int Count() => 1;
            }
            """,
            isolation: true);
        var driver = GeneratorRunner.CreateDriver().RunGenerators(compilation, TestContext.Current.CancellationToken);

        var tree = compilation.SyntaxTrees.First();
        var edited = compilation.ReplaceSyntaxTree(tree, GeneratorRunner.Parse(tree.ToString().Replace("=> 1;", "=> 2;", StringComparison.Ordinal)));
        var result = driver.RunGenerators(edited, TestContext.Current.CancellationToken).GetRunResult().Results.Single();

        var step = Assert.Single(result.TrackedSteps[MockMembersGenerator.ReferencedStaticClassesStep]);
        Assert.All(step.Outputs, static o => Assert.Contains(o.Reason, new[] { IncrementalStepRunReason.Cached, IncrementalStepRunReason.Unchanged }));
        Assert.Contains(result.GeneratedSources, static s => s.HintName == _referenced);
    }

    // Static classes a reference may have that get no mock class, and one that does
    private const string _ownlessClasses = """
        using System.Diagnostics.CodeAnalysis;

        namespace Tests;

        public static class Classic
        {
            public static string Shout(this string text) => text;
        }

        public static class Blocks
        {
            extension(string text)
            {
                public string Whisper() => text;
                public int Size => text.Length;
                public static string Blank => "";
            }
        }

        public static class Constants
        {
            public const int Max = 1;
            public static readonly int Min = 0;
        }

        public static class Empty
        {
        }

        [Experimental("TEST001")]
        public static class Preview
        {
            public static int Load() => 0;
        }

        internal static class Internal
        {
            public static int Load() => 0;
        }

        public static class Generic<T>
        {
            public static int Load() => 0;
        }

        public static class Outer
        {
            public static class Inner
            {
                public static int Load() => 0;
            }
        }

        public static class HasStatics
        {
            public static int Load() => 0;
            public static string Shout(this string text) => text;
        }
        """;
}
