using Microsoft.CodeAnalysis;

namespace Doppelganger.Generators.Tests;

/// <summary>
/// The setup members of extension methods on <c>IMockedExtensions&lt;T&gt;</c>, generated for the types the project calls
/// <c>SetupExtension</c> or <c>VerifyExtension</c> on, from every extension method of the referenced assemblies that
/// applies to them, whether a <c>using</c> brings it into scope or not.
/// </summary>
public class ExtensionMethodTests
{
    // Code under test, in a namespace the tests don't import
    private const string _library = """
        using System.ComponentModel;
        using System.Diagnostics.CodeAnalysis;
        using System.Threading.Tasks;

        namespace Library
        {
            public interface IShape
            {
                string Name { get; }

                string Describe(int width);
            }

            public interface ISequence<T>
            {
            }

            public interface IBag<T> : ISequence<T>
            {
                int Count { get; }
            }
        }

        namespace Library.Extensions
        {
            public static class SequenceExtensions
            {
                // TSource comes from the receiver: IsEmpty() on every ISequence<int>, through IBag<int>
                public static bool IsEmpty<TSource>(this ISequence<TSource> source) => true;
                public static TSource FirstOr<TSource>(this ISequence<TSource> source, TSource fallback) => fallback;
                public static Task<int> CountAsync<TSource>(this ISequence<TSource> source) => Task.FromResult(0);
                public static void Clear<TSource>(this ISequence<TSource> source) { }

                // Kept beside IBag<int>.Count: e.Count() and b.Count are on different receivers
                public static int Count<TSource>(this ISequence<TSource> source) => 0;

                // The non-generic one is kept, as C# prefers it
                public static int Sum(this ISequence<int> source) => 0;
                public static int Sum<TSource>(this ISequence<TSource> source) => 0;

                public static void Fill<TSource>(this ISequence<TSource> source, ref TSource value) { }
                public static bool TryFirst<TSource>(this ISequence<TSource> source, out TSource first) { first = default!; return false; }

                // Left out: TResult not given by the receiver, type parameter receiver, unsatisfied constraint, hidden,
                // experimental, error-obsolete, internal
                public static ISequence<TResult> Cast<TResult>(this ISequence<object> source) => null!;
                public static T Self<T>(this T value) => value;
                public static TShape Widest<TShape>(this ISequence<TShape> source) where TShape : IShape => default!;
                [EditorBrowsable(EditorBrowsableState.Never)] public static int Hidden<TSource>(this ISequence<TSource> source) => 0;
                [Experimental("LIB001")] public static int Preview<TSource>(this ISequence<TSource> source) => 0;
                [System.Obsolete("Gone", true)] public static int Gone<TSource>(this ISequence<TSource> source) => 0;
                internal static int Internal<TSource>(this ISequence<TSource> source) => 0;
            }

            public static class ShapeExtensions
            {
                public static string Describe(this IShape shape, string prefix = "a") => prefix;

                // Left out: IShape.Describe(int) has the same signature
                public static string Describe(this IShape shape, int width) => "";

                extension(IShape shape)
                {
                    public string Label => shape.Name;

                    public double Scaled(double factor) => factor;

                    // Left out: static
                    public static IShape Unit => null!;
                }

                extension<TSource>(ISequence<TSource> source)
                {
                    public bool None => true;

                    // Left out: TResult isn't given by the receiver
                    public TResult Fold<TResult>(TResult seed) => seed;
                }
            }

            // Left out, with all their members
            [EditorBrowsable(EditorBrowsableState.Never)]
            public static class HiddenExtensions
            {
                public static int Secret(this IShape shape) => 0;
            }

            [Experimental("LIB002")]
            public static class PreviewExtensions
            {
                public static int Early(this IShape shape) => 0;
            }
        }
        """;

    // Two libraries with an extension method of the same name and parameters for IShape
    private const string _duplicates = """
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

    private static readonly MetadataReference _libraryReference = GeneratorRunner.CompileLibrary(_library);

    [Fact]
    public Task Generate_ReferencedExtensionMethods_GetSetupMembersOnUse()
        => Verify(GeneratorRunner.RunIsolated(
            """
            using Doppelganger;
            using Library;
            using static Doppelganger.Arguments;

            namespace Tests
            {
                public static class Usage
                {
                    public static void Run()
                    {
                        var bag = new Mock<IBag<int>>();
                        bag.Setup(b => b.Count.Returns(2));
                        bag.SetupExtension(e => e.IsEmpty().Returns(true));
                        bag.SetupExtension(e => e.Count().Returns(3));
                        bag.SetupExtension(e => e.None.Returns(false));
                        bag.SetupExtension(e => e.CountAsync().Returns(3));
                        bag.SetupExtension(e => e.TryFirst(out Out(1)).Returns(true));
                        bag.SetupExtension(e => e.Fill(ref Ref(Any<int>())).Callback((ref int value) => value = 1));

                        var shape = new Mock<IShape>();
                        shape.SetupExtension(e => e.Label.Returns("label"));
                        shape.Setup(b => b.Describe(1).Returns("own"));
                        shape.VerifyExtension(e => e.Scaled(Any<double>()), t => t.Once);
                    }
                }
            }
            """,
            _libraryReference))
            .IgnoreGeneratedResult(static r => r.HintName is MockMembersGenerator.ReferencedStaticClassMocksHintName or "objectMockExtensions.g.cs");

    [Fact]
    public void Generate_MockWithoutSetupExtension_RegistersTheExtensionsOfItsType()
    {
        var sources = GeneratorRunner.RunIsolatedSources(
            """
            using Doppelganger;
            using Library;

            namespace Tests;

            public static class Usage
            {
                public static void Run()
                {
                    var bag = new Mock<IBag<int>>();
                    bag.Setup(b => b.Count.Returns(2));
                }
            }
            """,
            _libraryReference);

        // So the mock answers the user's own calls of them, and extensions on object only when named
        Assert.Contains("ExtensionMockSupport.Register(typeof(global::Library.ISequence<int>)", sources["DoppelgangerExtensionMocks.g.cs"], StringComparison.Ordinal);
        Assert.DoesNotContain("typeof(object)", sources["DoppelgangerExtensionMocks.g.cs"], StringComparison.Ordinal);
    }

    [Fact]
    public void Generate_LambdaStillBeingWritten_GeneratesExtensionMembers()
    {
        // This is what makes completion work on the first SetupExtension
        var compilation = GeneratorRunner.CreateCompilation(
            """
            using Doppelganger;
            using Library;

            namespace Tests;

            public static class Usage
            {
                public static void Run()
                {
                    var bag = new Mock<IBag<int>>();
                    bag.SetupExtension(e => e.
                }
            }
            """,
            isolation: true,
            _libraryReference);

        var result = GeneratorRunner.CreateDriver().RunGenerators(compilation, TestContext.Current.CancellationToken).GetRunResult().Results.Single();

        var source = Assert.Single(result.GeneratedSources, static s => s.HintName == "Library_ISequence_1_intMockExtensions.g.cs");
        Assert.Contains(" IsEmpty()", source.SourceText.ToString(), StringComparison.Ordinal);
    }

    [Fact]
    public void Generate_DuplicateExtensionMethods_OneInScopeGetsSetupMember()
    {
        var sources = GeneratorRunner.RunIsolatedSources(
            """
            using Doppelganger;
            using Library;
            using Library.First;

            namespace Tests;

            public static class Usage
            {
                public static void Run()
                {
                    var shape = new Mock<IShape>();
                    shape.SetupExtension(e => e.Tag().Returns("tag"));
                }
            }
            """,
            _libraryReference,
            GeneratorRunner.CompileLibrary(_duplicates, "Duplicates", _libraryReference));

        var members = sources["Library_IShapeMockExtensions.g.cs"];
        Assert.Contains("global::Library.First.Extensions.Tag", members, StringComparison.Ordinal);
        Assert.DoesNotContain("global::Library.Second.Extensions.Tag", members, StringComparison.Ordinal);
    }

    [Fact]
    public void Generate_DuplicatesNoUsingDecidesBetween_AreReportedWithoutSetupMember()
    {
        var compilation = GeneratorRunner.CreateCompilation(
            """
            using Doppelganger;
            using Library;

            namespace Tests;

            public static class Usage
            {
                public static void Run()
                {
                    var shape = new Mock<IShape>();
                    shape.SetupExtension(e => e.Tag().Returns("tag"));
                    shape.SetupExtension(e => e.Label.Returns("label"));
                }
            }
            """,
            isolation: true,
            _libraryReference,
            GeneratorRunner.CompileLibrary(_duplicates, "Duplicates", _libraryReference));

        GeneratorRunner.CreateDriver().RunGeneratorsAndUpdateCompilation(compilation, out var output, out var diagnostics, TestContext.Current.CancellationToken);

        var diagnostic = Assert.Single(diagnostics);
        Assert.Equal("DOPPEL007", diagnostic.Id);
        Assert.Equal(DiagnosticSeverity.Warning, diagnostic.Severity);
        Assert.Equal("Tag has no setup member: Library.First.Extensions and Library.Second.Extensions each have a Tag with the same parameters for Library.IShape; import the namespace of the one the code under test calls where SetupExtension or VerifyExtension is called", diagnostic.GetMessage(System.Globalization.CultureInfo.InvariantCulture));
        Assert.Equal(10, diagnostic.Location.GetLineSpan().StartLinePosition.Line);

        // The rest are generated, and the call to the missing member doesn't compile
        var members = output.SyntaxTrees.Single(static t => t.FilePath.EndsWith("Library_IShapeMockExtensions.g.cs", StringComparison.Ordinal)).ToString();
        Assert.Contains(" Label ", members, StringComparison.Ordinal);
        Assert.DoesNotContain("Tag", members, StringComparison.Ordinal);
        Assert.Contains(output.GetDiagnostics(TestContext.Current.CancellationToken), static d => d.Id == "CS1061");
    }

    [Fact]
    public void Generate_MockedTypeWithTypeParameters_GetsNoExtensionMembers()
    {
        var compilation = GeneratorRunner.CreateCompilation(
            """
            using Doppelganger;
            using Library;

            namespace Tests;

            public static class Usage
            {
                public static void Run<T>(Mock<ISequence<T>> sequence)
                {
                    sequence.VerifyExtension(e => e.IsEmpty(), t => t.Once);
                }
            }
            """,
            isolation: true,
            _libraryReference);

        var result = GeneratorRunner.CreateDriver().RunGenerators(compilation, TestContext.Current.CancellationToken).GetRunResult().Results.Single();

        Assert.DoesNotContain(result.GeneratedSources, static s => s.HintName.EndsWith("MockExtensions.g.cs", StringComparison.Ordinal));
    }
}
