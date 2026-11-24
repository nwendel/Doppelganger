using System.Globalization;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using Simulacra.Generators;

namespace Doppelganger.Generators.Tests;

/// <summary>
/// Class mocks, run through both generators as in a project that uses Doppelganger: the <c>New</c> members of a class's
/// constructors only exist once the Doppelganger generator has run, and the Simulacra generator still sees the creation
/// and checks the class.
/// </summary>
public class ClassMockTests
{
    private static readonly CSharpParseOptions _parseOptions = new CSharpParseOptions(LanguageVersion.Preview)
        .WithFeatures([new("InterceptorsNamespaces", "Doppelganger.Interceptors")]);

    [Fact]
    public void New_lambda_compiles_and_picks_the_constructor_that_takes_it()
    {
        var result = Run("""
            using Doppelganger;

            namespace Tests;

            public class Asdf
            {
                public Asdf(string name) { }
                public virtual int VirtualMethod(int value) => value;
            }

            public class HasParameterlessCtor
            {
                public virtual int Count() => 0;
            }

            public class Usage
            {
                private readonly Mock<Asdf> _asdf = new(x => x.New("asdf"));

                public void Create()
                {
                    var m = new Mock<Asdf>(x => x.New("asdf"), MockBehavior.Strict);
                    var p = new Mock<HasParameterlessCtor>(x => x.New());
                    m.Setup(b => b.VirtualMethod(1).Returns(2));
                    m.Verify(c => c.VirtualMethod(1), Times.Once);
                }
            }
            """);

        Assert.Empty(result.Diagnostics);
        Assert.Contains("AsdfSimulacrum.g.cs", result.Generated);
        Assert.Contains("HasParameterlessCtorSimulacrum.g.cs", result.Generated);

        var tree = result.Output.SyntaxTrees.First();
        var model = result.Output.GetSemanticModel(tree);
        var constructors = tree.GetRoot(cancellationToken: TestContext.Current.CancellationToken).DescendantNodes().OfType<BaseObjectCreationExpressionSyntax>()
            .Select(c => (IMethodSymbol)model.GetSymbolInfo(c).Symbol!)
            .Select(static c => c.Parameters.FirstOrDefault()?.Type.ToDisplayString())
            .ToList();
        Assert.Equal(
            [
                "System.Func<Doppelganger.IMockConstructors<Tests.Asdf>, Doppelganger.IConstructorCall<Tests.Asdf>>",
                "System.Func<Doppelganger.IMockConstructors<Tests.Asdf>, Doppelganger.IConstructorCall<Tests.Asdf>>",
                "System.Func<Doppelganger.IMockConstructors<Tests.HasParameterlessCtor>, Doppelganger.IConstructorCall<Tests.HasParameterlessCtor>>",
            ],
            constructors);
    }

    [Fact]
    public void Interfaces_and_delegates_have_no_New_members()
    {
        var result = Run("""
            using System;
            using Doppelganger;

            namespace Tests;

            public interface IService { int Count(); }

            public static class Usage
            {
                public static void Create()
                {
                    _ = new Mock<IService>();
                    _ = new Mock<Func<int>>();
                    _ = new Mock<IService>(x => x.New());
                    _ = new Mock<Func<int>>(x => x.New());
                }
            }
            """);

        Assert.Equal(["CS1061", "CS1061"], result.Diagnostics.Select(static d => d.Id));
    }

    [Fact]
    public void Constructors_of_another_class_or_its_base_class_are_not_offered()
    {
        var result = Run("""
            using Doppelganger;

            namespace Tests;

            public class Base { public Base(int value) { } }
            public class Derived : Base { public Derived(string name) : base(0) { } }

            public static class Usage
            {
                public static void Create()
                {
                    _ = new Mock<Base>(x => x.New(1));
                    _ = new Mock<Derived>(x => x.New(1));
                }
            }
            """);

        Assert.Contains(result.Diagnostics, static d => d.Severity == DiagnosticSeverity.Error && d.Id.StartsWith("CS", StringComparison.Ordinal));
        Assert.DoesNotContain(result.Diagnostics, static d => d.Id.StartsWith("SIMULACRA", StringComparison.Ordinal));
    }

    [Theory]
    [InlineData("new Mock<Service>(x => x.New()).Setup(b => b.NonVirtual().Returns(1))")]
    [InlineData("new Mock<Derived>(x => x.New()).Setup(b => b.Virtual().Returns(1))")]
    [InlineData("new Mock<Derived>(x => x.New()).Setup(b => b.Hidden().Returns(1))")]
    public void Non_virtual_sealed_and_hiding_members_get_no_setup_members(string setup)
    {
        var result = Run($$"""
            using Doppelganger;

            namespace Tests;

            public class Service
            {
                public int NonVirtual() => 0;
                public virtual int Virtual() => 0;
                public virtual int Hidden() => 0;
            }

            public class Derived : Service
            {
                public sealed override int Virtual() => 1;
                public new int Hidden() => 1;
            }

            public static class Usage
            {
                public static void Create() => {{setup}};
            }
            """);

        Assert.Equal(["CS1061"], result.Diagnostics.Where(static d => d.Severity == DiagnosticSeverity.Error).Select(static d => d.Id));
    }

    [Theory]
    [InlineData("new Mock<SealedService>()", "SIMULACRA003", "'Tests.SealedService' cannot be proxied because it is a sealed class")]
    [InlineData("new Mock<Person>()", "SIMULACRA003", "'Tests.Person' cannot be proxied because it is a record")]
    [InlineData("new Mock<PrivateOnly>()", "SIMULACRA005", "'Tests.PrivateOnly' because it has no constructor that a class derived from it in this assembly can call; use an interface it implements instead, such as 'Tests.IRepository'")]
    [InlineData("new Mock<PrivateNoInterface>()", "SIMULACRA005", "give it a public or protected constructor, or an internal one with [InternalsVisibleTo] for this assembly")]
    [InlineData("new Mock<RefOnly>()", "SIMULACRA005", "'Tests.RefOnly'")]
    [InlineData("new Mock<Named>()", "SIMULACRA006", "Cannot generate a simulacrum for 'Tests.Named' at 'new Mock<Named>()': a class is created by choosing one of its constructors, its parameterless one included, as in new Mock<Named>(x => x.New(...))")]
    [InlineData("new Mock<Parameterless>()", "SIMULACRA006", "as in new Mock<Parameterless>(x => x.New(...))")]
    [InlineData("new Mock<Parameterless>(MockBehavior.Strict)", "SIMULACRA006", "'new Mock<Parameterless>(MockBehavior.Strict)'")]
    [InlineData("Helpers.MockOf<Parameterless>()", "SIMULACRA006", "'Helpers.MockOf<Parameterless>()'")]
    [InlineData("Simulacra.Simulacrum.Create<Parameterless>()", "SIMULACRA006", "'Simulacra.Simulacrum.Create<Parameterless>()'")]
    public void Classes_that_cannot_be_mocked_are_reported_at_the_creation(string call, string id, string message)
    {
        var result = Run($$"""
            using Doppelganger;

            namespace Tests;

            public interface IRepository { }
            public sealed class SealedService { }
            public record Person(string Name);
            public class PrivateOnly : IRepository { private PrivateOnly() { } }
            public class PrivateNoInterface { private PrivateNoInterface() { } }
            public class RefOnly { public RefOnly(ref int value) { } }
            public class Named { public Named(string name) { } }
            public class Parameterless { }

            public static class Helpers
            {
                [Simulacra.SimulacrumGenerator]
                public static Mock<T> MockOf<T>() where T : class => new();
            }

            public static class Usage
            {
                public static void Create() => _ = {{call}};
            }
            """);

        var diagnostic = Assert.Single(result.Diagnostics);
        Assert.Equal(id, diagnostic.Id);
        Assert.Equal(DiagnosticSeverity.Error, diagnostic.Severity);
        Assert.Contains(message, diagnostic.GetMessage(CultureInfo.InvariantCulture), StringComparison.Ordinal);
        Assert.Equal(call, diagnostic.Location.SourceTree!.ToString().Substring(diagnostic.Location.SourceSpan.Start, diagnostic.Location.SourceSpan.Length));
        Assert.Empty(result.Generated);
    }

    [Fact]
    public void Static_classes_do_not_compile_as_type_arguments()
    {
        var result = Run("""
            using Doppelganger;

            namespace Tests;

            public static class Helpers { }

            public static class Usage
            {
                public static void Create() => _ = new Mock<Helpers>();
            }
            """);

        Assert.Contains(result.Diagnostics, static d => d.Id == "CS0718");
        Assert.Empty(result.Generated);
    }

    [Fact]
    public void Internal_constructors_of_the_same_assembly_can_be_called()
    {
        var result = Run("""
            using Doppelganger;

            namespace Tests;

            public class Service
            {
                internal Service(int value) { }
                private protected Service(string name) { }
                public virtual int Count() => 0;
            }

            public static class Usage
            {
                public static void Create()
                {
                    _ = new Mock<Service>(x => x.New(1));
                    _ = new Mock<Service>(x => x.New("a"));
                }
            }
            """);

        Assert.Empty(result.Diagnostics);
        Assert.Contains("ServiceSimulacrum.g.cs", result.Generated);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void Internal_constructors_of_another_assembly_need_InternalsVisibleTo(bool visible)
    {
        var library = CompileLibrary($$"""
            {{(visible ? "[assembly: System.Runtime.CompilerServices.InternalsVisibleTo(\"Tests\")]" : string.Empty)}}

            namespace Library;

            public interface IService { }

            public class Service : IService
            {
                internal Service(int value) { }
                private protected Service(string name) { }
                public virtual int Count() => 0;
            }
            """);

        var result = Run(
            """
            using Doppelganger;
            using Library;

            namespace Tests;

            public static class Usage
            {
                public static void Create() => _ = new Mock<Service>(x => x.New(1));
            }
            """,
            library);

        if (visible)
        {
            Assert.Empty(result.Diagnostics);
            Assert.Contains("ServiceSimulacrum.g.cs", result.Generated);
            return;
        }

        // Without the New members, the lambda doesn't compile either
        var diagnostic = Assert.Single(result.Diagnostics, static d => d.Id.StartsWith("SIMULACRA", StringComparison.Ordinal));
        Assert.Equal("SIMULACRA005", diagnostic.Id);
        Assert.Contains("use an interface it implements instead, such as 'Library.IService'", diagnostic.GetMessage(CultureInfo.InvariantCulture), StringComparison.Ordinal);
        Assert.DoesNotContain("ServiceSimulacrum.g.cs", result.Generated);
    }

    [Fact]
    public void Inaccessible_abstract_members_of_another_assembly_are_reported()
    {
        var library = CompileLibrary("""
            namespace Library;

            public abstract class Service
            {
                internal abstract int Hidden();
                public virtual int Count() => 0;
            }
            """);

        var result = Run(
            """
            using Doppelganger;
            using Library;

            namespace Tests;

            public static class Usage
            {
                public static void Create() => _ = new Mock<Service>(x => x.New());
            }
            """,
            library);

        var diagnostic = Assert.Single(result.Diagnostics);
        Assert.Equal("SIMULACRA001", diagnostic.Id);
        Assert.Contains("it is abstract and not accessible from this assembly", diagnostic.GetMessage(CultureInfo.InvariantCulture), StringComparison.Ordinal);
    }

    [Fact]
    public void With_isolation_non_virtual_members_and_sealed_classes_are_hooked()
    {
        var result = Run(
            """
            using System;
            using Doppelganger;

            namespace Tests;

            public class Repository
            {
                public Repository(string connection) { }
                public int Load(int id) => id;
                public virtual int Count() => 0;
                public string Name { get; set; } = "";
                internal int Pending() => 0;
                public event EventHandler? Changed { add { } remove { } }
                public override string ToString() => "repository";
            }

            public sealed class Clock
            {
                public DateTime Now() => DateTime.Now;
                public override int GetHashCode() => 0;
            }

            public static class Usage
            {
                public static void Create()
                {
                    var repository = new Mock<Repository>();
                    repository.Setup(b => b.Load(1).Returns(2));
                    repository.Setup(b => b.Count().Returns(3));
                    repository.Setup(b => b.Name.Returns("a"));
                    repository.Setup(b => b.Pending().Returns(4));
                    repository.Verify(c => c.Load(Arguments.Any<int>()), Times.Once);
                    new Mock<Clock>().Setup(b => b.Now().Returns(DateTime.MinValue));
                }
            }
            """,
            IsolationReference);

        Assert.Empty(result.Diagnostics);
        var repository = result.Output.SyntaxTrees.Single(static t => t.FilePath.EndsWith("RepositorySimulacrum.g.cs", StringComparison.Ordinal)).ToString();
        var clock = result.Output.SyntaxTrees.Single(static t => t.FilePath.EndsWith("ClockSimulacrum.g.cs", StringComparison.Ordinal)).ToString();

        // The virtual member is overridden, the others hooked; ToString keeps its own implementation
        Assert.Contains("public override int Count()", repository, StringComparison.Ordinal);
        Assert.Contains("__hooks = [__method", repository, StringComparison.Ordinal);
        Assert.Contains("SimulacrumHooks.Hook(__hooks);", repository, StringComparison.Ordinal);
        Assert.Contains("\"Load\"", repository, StringComparison.Ordinal);
        Assert.Contains("\"get_Name\"", repository, StringComparison.Ordinal);
        Assert.Contains("\"Pending\"", repository, StringComparison.Ordinal);
        Assert.Contains("\"add_Changed\"", repository, StringComparison.Ordinal);
        Assert.DoesNotContain("ToString", repository, StringComparison.Ordinal);

        // Without a constructor, the derived simulacrum is created without running one
        Assert.Contains("Create(global::Simulacra.SimulacrumConstructor? constructor,", repository, StringComparison.Ordinal);
        Assert.Contains("GetUninitializedObject(typeof(RepositorySimulacrum))", repository, StringComparison.Ordinal);

        // A sealed class is created as itself: without a constructor, uninitialized and registered with its pipeline;
        // with one, registered, then its constructor is run on it
        Assert.Contains("internal static class ClockSimulacrum", clock, StringComparison.Ordinal);
        Assert.Contains("return global::Simulacra.Isolation.SimulacrumHooks.CreateUninitialized(typeof(global::Tests.Clock), pipeline);", clock, StringComparison.Ordinal);
        Assert.Contains("__constructor0 = global::Simulacra.SimulacrumReflection.GetConstructor(typeof(global::Tests.Clock), []);", clock, StringComparison.Ordinal);
        Assert.Contains("return global::Simulacra.Isolation.SimulacrumHooks.Construct(__constructor0, [.. constructor.Arguments], pipeline);", clock, StringComparison.Ordinal);
        Assert.DoesNotContain("GetHashCode", clock, StringComparison.Ordinal);

        var registration = result.Output.SyntaxTrees.Single(static t => t.FilePath.EndsWith("SimulacraRegistration.g.cs", StringComparison.Ordinal)).ToString();
        Assert.Contains("global::Simulacra.Simulacrum.RegisterIsolated([typeof(global::Tests.Clock)], ClockSimulacrum.Create);", registration, StringComparison.Ordinal);
    }

    [Fact]
    public void With_isolation_classes_get_no_New_members()
    {
        var result = Run(
            """
            using Doppelganger;

            namespace Tests;

            public class Repository
            {
                public Repository(string connection) { }
                public int Load(int id) => id;
            }

            public static class Usage
            {
                public static void Create() => _ = new Mock<Repository>(x => x.New("db"));
            }
            """,
            IsolationReference);

        Assert.Contains(result.Diagnostics, static d => d.Id == "CS1061");
        Assert.DoesNotContain(result.Diagnostics, static d => d.Id.StartsWith("SIMULACRA", StringComparison.Ordinal));
        Assert.DoesNotContain(result.Output.SyntaxTrees, static t => t.ToString().Contains("IMockConstructors<global::Tests.Repository>", StringComparison.Ordinal));
    }

    [Fact]
    public void With_isolation_classes_are_created_without_naming_a_constructor()
    {
        var result = Run(
            """
            using Doppelganger;
            using Simulacra;

            namespace Tests;

            public class Repository
            {
                public Repository(string connection) { }
                public int Load(int id) => id;
            }

            public sealed class Clock
            {
                private Clock() { }
                public int Now() => 0;
            }

            public static class Usage
            {
                [SimulacrumGenerator]
                private static Mock<T> StrictMock<T>() where T : class => new(MockBehavior.Strict);

                public static void Create()
                {
                    new Mock<Repository>().Setup(b => b.Load(1).Returns(2));
                    StrictMock<Repository>().Setup(b => b.Load(1).Returns(2));
                    Mock<Clock> clock = new();
                    clock.Setup(b => b.Now().Returns(1));
                    _ = Simulacrum.Create<Repository>();
                }
            }
            """,
            IsolationReference);

        Assert.Empty(result.Diagnostics);
    }

    [Theory]
    [InlineData("b.Generic<int>(1).Returns(1)")]
    [InlineData("b.Increment(ref Arguments.Ref(1)).Returns(1)")]
    [InlineData("b.Static().Returns(1)")]
    [InlineData("b.Protected().Returns(1)")]
    public void With_isolation_members_the_profiler_cannot_hook_get_no_setup_members(string setup)
    {
        var result = Run(
            $$"""
            using Doppelganger;

            namespace Tests;

            public class Service
            {
                public T Generic<T>(T value) => value;
                public int Increment(ref int value) => value++;
                public static int Static() => 0;
                protected int Protected() => 0;
            }

            public static class Usage
            {
                public static void Create() => new Mock<Service>().Setup(b => {{setup}});
            }
            """,
            IsolationReference);

        Assert.Contains(result.Diagnostics, static d => d.Severity == DiagnosticSeverity.Error && d.Id.StartsWith("CS", StringComparison.Ordinal));
        Assert.DoesNotContain(result.Diagnostics, static d => d.Id.StartsWith("SIMULACRA", StringComparison.Ordinal));
    }

    [Fact]
    public void Without_isolation_a_sealed_class_points_to_the_package()
    {
        var result = Run("""
            using Doppelganger;

            namespace Tests;

            public sealed class Clock { }

            public static class Usage
            {
                public static void Create() => _ = new Mock<Clock>(x => x.New());
            }
            """);

        var diagnostic = Assert.Single(result.Diagnostics, static d => d.Id.StartsWith("SIMULACRA", StringComparison.Ordinal));
        Assert.Equal("SIMULACRA003", diagnostic.Id);
        Assert.Contains("reference Doppelganger.Isolation to mock sealed classes", diagnostic.GetMessage(CultureInfo.InvariantCulture), StringComparison.Ordinal);
    }

    private static PortableExecutableReference IsolationReference => MetadataReference.CreateFromFile(typeof(Simulacra.Isolation.SimulacrumHooks).Assembly.Location);

    private static PortableExecutableReference CompileLibrary(string source)
    {
        var compilation = CSharpCompilation.Create(
            "Library",
            [CSharpSyntaxTree.ParseText(source, _parseOptions)],
            References(),
            new CSharpCompilationOptions(OutputKind.DynamicallyLinkedLibrary, nullableContextOptions: NullableContextOptions.Enable));

        using var stream = new MemoryStream();
        var emit = compilation.Emit(stream);
        Assert.True(emit.Success, string.Join(Environment.NewLine, emit.Diagnostics));
        return MetadataReference.CreateFromImage(stream.ToArray());
    }

    /// <summary>
    /// Runs both generators and returns the generator diagnostics and the output's warnings and errors, the names of the
    /// generated files but the registration, and the output.
    /// </summary>
    private static (IReadOnlyList<Diagnostic> Diagnostics, IReadOnlyList<string> Generated, Compilation Output) Run(string source, params MetadataReference[] references)
    {
        var compilation = CSharpCompilation.Create(
            "Tests",
            [CSharpSyntaxTree.ParseText(source, _parseOptions)],
            [.. References(), .. references],
            new CSharpCompilationOptions(OutputKind.DynamicallyLinkedLibrary, nullableContextOptions: NullableContextOptions.Enable));

        var driver = CSharpGeneratorDriver.Create([new SimulacraGenerator().AsSourceGenerator(), new MockMembersGenerator().AsSourceGenerator()], parseOptions: _parseOptions)
            .RunGeneratorsAndUpdateCompilation(compilation, out var output, out var diagnostics);

        var generated = driver.GetRunResult().Results
            .Where(static r => r.Generator.GetGeneratorType() == typeof(SimulacraGenerator))
            .SelectMany(static r => r.GeneratedSources)
            .Select(static s => s.HintName)
            .Where(static n => n != "SimulacraRegistration.g.cs")
            .ToList();

        return ([.. diagnostics, .. output.GetDiagnostics().Where(static d => d.Severity >= DiagnosticSeverity.Warning)], generated, output);
    }

    private static IEnumerable<MetadataReference> References()
        =>
        [
            .. ((string)AppContext.GetData("TRUSTED_PLATFORM_ASSEMBLIES")!).Split(Path.PathSeparator).Where(static path => !path.EndsWith("Simulacra.Isolation.dll", StringComparison.OrdinalIgnoreCase)).Select(static path => MetadataReference.CreateFromFile(path)),
            MetadataReference.CreateFromFile(typeof(Mock<>).Assembly.Location),
            MetadataReference.CreateFromFile(typeof(Simulacra.Simulacrum).Assembly.Location),
        ];
}
