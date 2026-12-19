using Microsoft.CodeAnalysis;

namespace Doppelganger.Generators.Tests;

/// <summary>
/// The setup members of static extension members on <c>IMockedStaticExtensions&lt;T&gt;</c>, generated for the types a
/// static mock's <c>SetupExtension</c> or <c>VerifyExtension</c> is called for, from every static extension member of
/// the referenced assemblies declared for exactly that type, whether a <c>using</c> brings it into scope or not.
/// </summary>
public class StaticExtensionMemberTests
{
    // Code under test, in a namespace the tests don't import
    private const string _library = """
        using System;
        using System.ComponentModel;
        using System.Diagnostics.CodeAnalysis;
        using System.IO;

        namespace Library
        {
            public static class Settings
            {
                public static int Version => 1;

                public static string Name(int id) => "";
            }
        }

        namespace Library.Extensions
        {
            public static class SettingsExtensions
            {
                extension(Settings)
                {
                    public static string Theme => "";

                    public static int Limit { get => 0; set { } }

                    public static void Reset() { }

                    public static string Name(string key) => key;

                    // Left out: Settings.Name(int) wins
                    public static string Name(int id) => "";
                }
            }

            public static class DateTimeExtensions
            {
                extension(DateTime date)
                {
                    public static DateTime Tomorrow => default;

                    public static DateTime StartOfMonth(int year, int month = 1) => default;

                    public static bool TryStartOfMonth(string text, out DateTime start) { start = default; return false; }

                    public static void Fill(ref int value) { }

                    // Left out: DateTime.Now wins; generic, hidden, experimental, error-obsolete, internal; and an
                    // instance member, which is for Mock<T>.SetupExtension
                    public static DateTime Now => default;
                    public static T Default<T>() => default!;
                    [EditorBrowsable(EditorBrowsableState.Never)] public static int Hidden => 0;
                    [Experimental("LIB001")] public static int Preview => 0;
                    [Obsolete("Gone", true)] public static int Gone => 0;
                    internal static int Internal => 0;
                    public string Instance => "";
                }

                // Left out: a generic block
                extension<T>(T[])
                {
                    public static int Rank => 1;
                }
            }

            public static class StreamExtensions
            {
                // Only for StaticMock<Stream>, not for a derived type
                extension(Stream)
                {
                    public static Stream Nothing => Stream.Null;
                }
            }

            // Left out, with all their members
            [EditorBrowsable(EditorBrowsableState.Never)]
            public static class HiddenExtensions
            {
                extension(DateTime)
                {
                    public static int Secret => 0;
                }
            }

            [Experimental("LIB002")]
            public static class PreviewExtensions
            {
                extension(DateTime)
                {
                    public static int Early => 0;
                }
            }
        }
        """;

    // Two libraries with a static extension property of the same name for DateTime
    private const string _duplicates = """
        namespace Library.First
        {
            public static class Extensions
            {
                extension(System.DateTime)
                {
                    public static string Tag => "first";
                }
            }
        }

        namespace Library.Second
        {
            public static class Extensions
            {
                extension(System.DateTime)
                {
                    public static string Tag => "second";
                }
            }
        }
        """;

    private static readonly MetadataReference _libraryReference = GeneratorRunner.CompileLibrary(_library);

    [Fact]
    public Task Generate_StaticExtensionMembers_GetSetupMembersOnUse()
        => Verify(GeneratorRunner.RunIsolated(
            """
            using System;
            using Doppelganger;
            using Library;
            using static Doppelganger.Arguments;

            namespace Tests
            {
                public static class Usage
                {
                    public static void Run()
                    {
                        using var clock = new StaticMock<DateTime>();
                        clock.SetupExtension(e => e.Tomorrow.Returns(new DateTime(2026, 1, 2)));
                        clock.VerifyExtension(e => e.StartOfMonth(2026, Any<int>()), t => t.Once);
                        clock.SetupExtension(e => e.TryStartOfMonth(Any<string>(), out Out(new DateTime(2026, 1, 1))).Returns(true));

                        using var settings = new SettingsStaticMock();
                        settings.SetupExtension(e => e.Limit.Set(Any<int>()));
                        settings.SetupExtension(e => e.Reset());
                        settings.VerifyExtension(e => e.Name("key"), t => t.Once);
                    }
                }
            }
            """,
            _libraryReference))
            .IgnoreGeneratedResult(static r => r.HintName is MockMembersGenerator.ReferencedStaticClassMocksHintName or "System_DateTimeStaticMembers.g.cs");

    [Fact]
    public void Generate_LeftOutMembers_GetNoSetupMember()
    {
        var sources = GeneratorRunner.RunIsolatedSources(
            """
            using System;
            using Doppelganger;

            namespace Tests;

            public static class Usage
            {
                public static void Run()
                {
                    using var clock = new StaticMock<DateTime>();
                    clock.VerifyExtension(e => e.Tomorrow, t => t.Once);
                }
            }
            """,
            _libraryReference);

        var members = sources["System_DateTimeStaticExtensions.g.cs"];
        Assert.Contains(" Tomorrow ", members, StringComparison.Ordinal);
        Assert.Contains(" StartOfMonth(", members, StringComparison.Ordinal);
        Assert.Contains(" Fill(ref int value)", members, StringComparison.Ordinal);
        foreach (var name in new[] { " Now ", "Default", "Hidden", "Preview", "Gone", "Internal", "Instance", "Rank", "Secret", "Early" })
        {
            Assert.DoesNotContain(name, members, StringComparison.Ordinal);
        }
    }

    [Fact]
    public void Generate_OwnStaticWithSameParameters_WinsOverTheExtension()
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
                    using var settings = new SettingsStaticMock();
                    settings.VerifyExtension(e => e.Name("key"), t => t.Once);
                }
            }
            """,
            _libraryReference);

        var members = sources["Library_SettingsStaticExtensions.g.cs"];
        Assert.Contains(" Name(string key)", members, StringComparison.Ordinal);
        Assert.DoesNotContain(" Name(int id)", members, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("using var clock = new StaticMock<DateTime>();\n        clock.SetupExtension(e => e.", "System_DateTimeStaticExtensions.g.cs", " Tomorrow ")]
    [InlineData("using var settings = new SettingsStaticMock();\n        settings.SetupExtension(e => e.", "Library_SettingsStaticExtensions.g.cs", " Theme ")]
    public void Generate_LambdaStillBeingWritten_GeneratesStaticExtensionMembers(string statements, string hintName, string member)
    {
        // This is what makes completion work on the first SetupExtension
        var compilation = GeneratorRunner.CreateCompilation(
            $$"""
            using System;
            using Doppelganger;
            using Library;

            namespace Tests;

            public static class Usage
            {
                public static void Run()
                {
                    {{statements}}
                }
            }
            """,
            isolation: true,
            _libraryReference);

        var result = GeneratorRunner.CreateDriver().RunGenerators(compilation, TestContext.Current.CancellationToken).GetRunResult().Results.Single();

        var source = Assert.Single(result.GeneratedSources, s => s.HintName == hintName);
        Assert.Contains(member, source.SourceText.ToString(), StringComparison.Ordinal);
    }

    [Fact]
    public void Generate_StaticMockWithoutSetupExtension_RegistersTheStaticExtensionsOfItsType()
    {
        var sources = GeneratorRunner.RunIsolatedSources(
            """
            using System;
            using Doppelganger;
            using Library;

            namespace Tests;

            public static class Usage
            {
                public static void Run()
                {
                    using var clock = new StaticMock<DateTime>();
                    clock.Setup(s => s.Now.Returns(default));
                    using var settings = new SettingsStaticMock();
                    settings.Setup(s => s.Version.Returns(2));
                }
            }
            """,
            _libraryReference);

        // So the static mocks answer the user's own calls of them
        var registration = sources["DoppelgangerStaticExtensionMocks.g.cs"];
        Assert.Contains("RegisterExtensions(typeof(global::System.DateTime)", registration, StringComparison.Ordinal);
        Assert.Contains("RegisterExtensions(typeof(global::Library.Settings)", registration, StringComparison.Ordinal);
    }

    [Fact]
    public void Generate_DerivedType_GetsNoStaticExtensionsOfItsBase()
    {
        var compilation = GeneratorRunner.CreateCompilation(
            """
            using System.IO;
            using Doppelganger;

            namespace Tests;

            public static class Usage
            {
                public static void Run()
                {
                    using var memory = new StaticMock<MemoryStream>();
                    memory.SetupExtension(e => e.Nothing.Returns(Stream.Null));
                    using var stream = new StaticMock<Stream>();
                    stream.SetupExtension(e => e.Nothing.Returns(Stream.Null));
                }
            }
            """,
            isolation: true,
            _libraryReference);

        GeneratorRunner.CreateDriver().RunGeneratorsAndUpdateCompilation(compilation, out var output, out _, TestContext.Current.CancellationToken);

        var sources = output.SyntaxTrees.ToDictionary(static t => Path.GetFileName(t.FilePath), static t => t.ToString());
        Assert.Contains(" Nothing ", sources["System_IO_StreamStaticExtensions.g.cs"], StringComparison.Ordinal);
        Assert.DoesNotContain("System_IO_MemoryStreamStaticExtensions.g.cs", sources.Keys);
        var error = Assert.Single(output.GetDiagnostics(TestContext.Current.CancellationToken), static d => d.Severity == DiagnosticSeverity.Error);

        // Its receiver, IMockedStaticExtensions<MemoryStream>, doesn't convert to that of Stream's
        Assert.Equal("CS1929", error.Id);
        Assert.Equal(10, error.Location.GetLineSpan().StartLinePosition.Line);
    }

    [Fact]
    public void Generate_StaticExtensionUse_LeavesTheMockClassesAsTheyWere()
    {
        const string usage = """
            using Doppelganger;
            using Library;

            namespace Tests;

            public static class Usage
            {
                public static void Run()
                {
                    using var settings = new SettingsStaticMock();
                    settings.Setup(s => s.Version.Returns(2));
                    // settings.SetupExtension(e => e.Theme.Returns("dark"));
                }
            }
            """;

        var without = GeneratorRunner.RunIsolatedSources(usage, _libraryReference);
        var with = GeneratorRunner.RunIsolatedSources(usage.Replace("// ", string.Empty, StringComparison.Ordinal), _libraryReference);

        Assert.Contains("Library_SettingsStaticExtensions.g.cs", with.Keys);
        Assert.Equal(without[MockMembersGenerator.ReferencedStaticClassMocksHintName], with[MockMembersGenerator.ReferencedStaticClassMocksHintName]);
        Assert.Equal(without["Library.SettingsStaticMock.Members.g.cs"], with["Library.SettingsStaticMock.Members.g.cs"]);
    }

    [Fact]
    public void Generate_DuplicateStaticExtensions_OneInScopeGetsSetupMember()
    {
        var sources = GeneratorRunner.RunIsolatedSources(
            """
            using System;
            using Doppelganger;
            using Library.Second;

            namespace Tests;

            public static class Usage
            {
                public static void Run()
                {
                    using var clock = new StaticMock<DateTime>();
                    clock.SetupExtension(e => e.Tag.Returns("tag"));
                }
            }
            """,
            _libraryReference,
            GeneratorRunner.CompileLibrary(_duplicates, "Duplicates"));

        var members = sources["System_DateTimeStaticExtensions.g.cs"];
        Assert.Contains("global::Library.Second.Extensions.get_Tag", members, StringComparison.Ordinal);
        Assert.DoesNotContain("global::Library.First.Extensions.get_Tag", members, StringComparison.Ordinal);
    }

    [Fact]
    public void Generate_DuplicatesNoUsingDecidesBetween_AreReportedWithoutSetupMember()
    {
        var compilation = GeneratorRunner.CreateCompilation(
            """
            using System;
            using Doppelganger;

            namespace Tests;

            public static class Usage
            {
                public static void Run()
                {
                    using var clock = new StaticMock<DateTime>();
                    clock.SetupExtension(e => e.Tag.Returns("tag"));
                    clock.SetupExtension(e => e.Tomorrow.Returns(default));
                }
            }
            """,
            isolation: true,
            _libraryReference,
            GeneratorRunner.CompileLibrary(_duplicates, "Duplicates"));

        GeneratorRunner.CreateDriver().RunGeneratorsAndUpdateCompilation(compilation, out var output, out var diagnostics, TestContext.Current.CancellationToken);

        var diagnostic = Assert.Single(diagnostics);
        Assert.Equal("DOPPEL007", diagnostic.Id);
        Assert.Equal("Tag has no setup member: Library.First.Extensions and Library.Second.Extensions each have a Tag with the same parameters for System.DateTime; import the namespace of the one the code under test calls where SetupExtension or VerifyExtension is called", diagnostic.GetMessage(System.Globalization.CultureInfo.InvariantCulture));
        Assert.Equal(10, diagnostic.Location.GetLineSpan().StartLinePosition.Line);

        // The rest are generated, and the use of the missing member doesn't compile
        var members = output.SyntaxTrees.Single(static t => t.FilePath.EndsWith("System_DateTimeStaticExtensions.g.cs", StringComparison.Ordinal)).ToString();
        Assert.Contains(" Tomorrow ", members, StringComparison.Ordinal);
        Assert.DoesNotContain("Tag", members, StringComparison.Ordinal);
        Assert.Contains(output.GetDiagnostics(TestContext.Current.CancellationToken), static d => d.Id == "CS1061");
    }
}
