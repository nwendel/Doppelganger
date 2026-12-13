using System.Globalization;

namespace Simulacra.Generators.Tests;

public class SimulacraGeneratorTests
{
    [Fact]
    public void Generate_NoCallSites_GeneratesNothing()
    {
        var result = GeneratorRunner.Run("""
            namespace Tests;

            public interface IService
            {
                void Run();
            }
            """);

        Assert.Empty(result.Sources);
        Assert.Empty(result.GeneratorDiagnostics);
    }

    [Fact]
    public void Generate_CallSite_GeneratesSimulacrumAndRegistration()
    {
        var result = GeneratorRunner.Run("""
            using Simulacra;

            namespace Tests;

            public interface IService
            {
                int Run(string value);
            }

            public static class Usage
            {
                public static IService Create() => Simulacrum.Create<IService>();
            }
            """);

        Assert.Empty(result.GeneratorDiagnostics);
        Assert.Empty(result.CompilationDiagnostics);
        Assert.Equal(["IServiceSimulacrum.g.cs", "SimulacraRegistration.g.cs"], result.Sources.Keys.Order());
        Assert.Contains("int global::Tests.IService.Run(string value)", result.Sources["IServiceSimulacrum.g.cs"], StringComparison.Ordinal);
    }

    [Fact]
    public void Generate_SameSetFromSeveralCallSites_GeneratesOneSimulacrum()
    {
        var result = GeneratorRunner.Run("""
            using Simulacra;

            namespace Tests;

            public interface IA { }
            public interface IB { }

            public static class Usage
            {
                public static void Create()
                {
                    Simulacrum.Create<IA, IB>();
                    Simulacrum.Create<IB, IA>();
                    Simulacrum.Create<IA, IB>();
                }
            }
            """);

        Assert.Empty(result.CompilationDiagnostics);
        Assert.Equal(["IAIBSimulacrum.g.cs", "SimulacraRegistration.g.cs"], result.Sources.Keys.Order());
    }

    [Fact]
    public void Generate_CustomFactory_GeneratesForOuterCallSiteOnly()
    {
        var result = GeneratorRunner.Run("""
            using Simulacra;

            namespace Tests;

            public interface IService { }

            public static class Stub
            {
                [SimulacrumGenerator]
                public static T Of<T>() where T : class => Simulacrum.Create<T>();
            }

            public static class Usage
            {
                public static IService Create() => Stub.Of<IService>();
            }
            """);

        Assert.Empty(result.GeneratorDiagnostics);
        Assert.Empty(result.CompilationDiagnostics);
        Assert.Equal(["IServiceSimulacrum.g.cs", "SimulacraRegistration.g.cs"], result.Sources.Keys.Order());
    }

    [Fact]
    public void Generate_MethodWithoutAttribute_GeneratesNothing()
    {
        var result = GeneratorRunner.Run("""
            namespace Tests;

            public interface IService { }

            public static class Factory
            {
                public static T Of<T>() where T : class => null!;
            }

            public static class Usage
            {
                public static IService Create() => Factory.Of<IService>();
            }
            """);

        Assert.Empty(result.Sources);
    }

    [Fact]
    public void Generate_SameNameInDifferentNamespaces_GeneratesDistinctClasses()
    {
        var result = GeneratorRunner.Run("""
            using Simulacra;

            namespace First
            {
                public interface IService { }
            }

            namespace Second
            {
                public interface IService { }

                public static class Usage
                {
                    public static void Create()
                    {
                        Simulacrum.Create<First.IService>();
                        Simulacrum.Create<Second.IService>();
                    }
                }
            }
            """);

        Assert.Empty(result.CompilationDiagnostics);
        Assert.Equal(["IServiceSimulacrum.g.cs", "IServiceSimulacrum2.g.cs", "SimulacraRegistration.g.cs"], result.Sources.Keys.Order());
    }

    [Fact]
    public void Generate_RefStructParameter_ReportsUnsupportedMember()
    {
        var result = GeneratorRunner.Run("""
            using System;
            using Simulacra;

            namespace Tests;

            public interface IService
            {
                void Write(ReadOnlySpan<byte> data);
            }

            public static class Usage
            {
                public static IService Create() => Simulacrum.Create<IService>();
            }
            """);

        var diagnostic = Assert.Single(result.GeneratorDiagnostics);
        Assert.Equal("SIMULACRA001", diagnostic.Id);
        Assert.Contains("Write", diagnostic.GetMessage(CultureInfo.InvariantCulture), StringComparison.Ordinal);
        Assert.Empty(result.Sources);
    }

    [Fact]
    public void Generate_StaticAbstractMembers_ReportsEachMemberOnce()
    {
        var result = GeneratorRunner.Run("""
            using Simulacra;

            namespace Tests;

            public interface IService
            {
                static abstract IService Create();
                static abstract int Count { get; set; }
                static abstract IService operator +(IService left, IService right);
                string Name();
            }

            public sealed class Stub<T>
                where T : class
            {
                [SimulacrumGenerator]
                public Stub() => Instance = Simulacrum.Create<T>();

                public T Instance { get; }
            }

            public static class Usage
            {
                public static IService Create() => new Stub<IService>().Instance;
            }
            """);

        Assert.Equal(3, result.GeneratorDiagnostics.Length);
        Assert.All(result.GeneratorDiagnostics, static d => Assert.Equal("SIMULACRA001", d.Id));
        Assert.Contains(result.CompilationDiagnostics, static d => d.Id == "CS8920");
        Assert.Empty(result.Sources);
    }

    [Fact]
    public void Generate_StaticVirtualMembers_KeepTheirDefault()
    {
        var result = GeneratorRunner.Run("""
            using Simulacra;

            namespace Tests;

            public interface IService
            {
                static virtual string Create() => "default";
                string Name();
            }

            public static class Usage
            {
                public static IService Create() => Simulacrum.Create<IService>();
            }
            """);

        Assert.Empty(result.GeneratorDiagnostics);
        Assert.Empty(result.CompilationDiagnostics);
        Assert.Contains("IServiceSimulacrum.g.cs", result.Sources.Keys);
    }

    [Fact]
    public void Generate_RefReturn_ReportsUnsupportedMember()
    {
        var result = GeneratorRunner.Run("""
            using Simulacra;

            namespace Tests;

            public interface IService
            {
                ref int Value();
            }

            public static class Usage
            {
                public static IService Create() => Simulacrum.Create<IService>();
            }
            """);

        Assert.Equal("SIMULACRA001", Assert.Single(result.GeneratorDiagnostics).Id);
    }

    [Fact]
    public void Generate_PrivateNestedInterface_ReportsInaccessible()
    {
        var result = GeneratorRunner.Run("""
            using Simulacra;

            namespace Tests;

            public class Outer
            {
                private interface IHidden { }

                public static object Create() => Simulacrum.Create<IHidden>();
            }
            """);

        Assert.Equal("SIMULACRA002", Assert.Single(result.GeneratorDiagnostics).Id);
        Assert.Empty(result.Sources);
    }

    [Fact]
    public void Generate_MoreMembersThanTheTemplateLoopLimit_Compiles()
    {
        var members = string.Join(Environment.NewLine, Enumerable.Range(0, 1200).Select(static i => $"    global::System.Collections.Generic.Dictionary<string, global::System.Collections.Generic.List<int>> Method{i}(string first, int second, global::System.Collections.Generic.IReadOnlyList<string> third, long fourth, global::System.Collections.Generic.Dictionary<string, global::System.Collections.Generic.List<int>> fifth);"));
        var result = GeneratorRunner.Run($$"""
            using Simulacra;

            namespace Tests;

            public interface IHuge
            {
            {{members}}
            }

            public static class Usage
            {
                public static IHuge Create() => Simulacrum.Create<IHuge>();
            }
            """);

        Assert.Empty(result.GeneratorDiagnostics);
        Assert.Empty(result.CompilationDiagnostics);
        var source = result.Sources["IHugeSimulacrum.g.cs"];
        Assert.Contains("global::Tests.IHuge.Method1199(string first", source, StringComparison.Ordinal);

        // Past Scriban's default output limit of 1 MB, which would truncate the source
        Assert.True(source.Length > 1024 * 1024, $"Only {source.Length} characters were generated.");
    }

    [Fact]
    public void Generate_ParamsParameters_KeepParams()
    {
        var result = GeneratorRunner.Run("""
            using System.Collections.Generic;
            using Simulacra;

            namespace Tests;

            public interface IService
            {
                bool Authenticate(params string[] names);
                int Sum(int first, params IEnumerable<int> rest);
            }

            public static class Usage
            {
                public static IService Create() => Simulacrum.Create<IService>();
            }
            """);

        Assert.Empty(result.GeneratorDiagnostics);
        Assert.Empty(result.CompilationDiagnostics);
        var source = result.Sources["IServiceSimulacrum.g.cs"];
        Assert.Contains("bool global::Tests.IService.Authenticate(params string[] names)", source, StringComparison.Ordinal);
        Assert.Contains("int global::Tests.IService.Sum(int first, params global::System.Collections.Generic.IEnumerable<int> rest)", source, StringComparison.Ordinal);
    }

    [Fact]
    public void Generate_OptionalParameters_KeepTheirDefaults()
    {
        var result = GeneratorRunner.Run("""
            using System.Threading;
            using System.Threading.Tasks;
            using Simulacra;

            namespace Tests;

            public enum Level { Low, High, Flags = 4 }

            public interface IService
            {
                Task SaveAsync(string name, CancellationToken cancellationToken = default);
                void Log(string message, int level = 3, string? category = null, Level kind = Level.High, char separator = '\n',
                    double ratio = 1.5, float scale = 2.5f, decimal price = 1.25m, int? limit = 5, bool enabled = true, long offset = -1,
                    string text = "a \"quoted\" text", double missing = double.NaN, Level? optionalKind = null, object? state = null,
                    Level combined = (Level)5, uint mask = 7, ulong big = ulong.MaxValue, float tiny = float.NegativeInfinity, byte small = 255);
                T Get<T>(T fallback = default!);
            }

            public static class Usage
            {
                public static IService Create() => Simulacrum.Create<IService>();
            }
            """);

        Assert.Empty(result.GeneratorDiagnostics);
        Assert.Empty(result.CompilationDiagnostics);
        var source = result.Sources["IServiceSimulacrum.g.cs"];
        Assert.Contains("global::System.Threading.CancellationToken cancellationToken = default)", source, StringComparison.Ordinal);
        Assert.Contains(
            "void global::Tests.IService.Log(string message, int level = 3, string? category = null, global::Tests.Level kind = global::Tests.Level.High, char separator = '\\n', "
            + "double ratio = 1.5, float scale = 2.5F, decimal price = 1.25M, int? limit = 5, bool enabled = true, long offset = -1L, "
            + "string text = \"a \\\"quoted\\\" text\", double missing = double.NaN, global::Tests.Level? optionalKind = null, object? state = null, "
            + "global::Tests.Level combined = (global::Tests.Level)(5), uint mask = 7U, ulong big = 18446744073709551615UL, float tiny = float.NegativeInfinity, byte small = 255)",
            source,
            StringComparison.Ordinal);
        Assert.Contains("T global::Tests.IService.Get<T>(T fallback = default!)", source, StringComparison.Ordinal);
    }

    [Fact]
    public void Generate_NullableAnnotations_MatchTheInterface()
    {
        var result = GeneratorRunner.Run("""
            using System;
            using System.Collections.Generic;
            using System.Diagnostics.CodeAnalysis;
            using System.Threading.Tasks;
            using Simulacra;

            namespace Tests;

            public interface IService<TItem> where TItem : class?
            {
                string? Name { get; set; }
                TItem? Current { get; }
                string? this[string? key] { get; set; }
                string? Find(string? key, string required);
                Task<string?> FindAsync(string? key);
                List<string?>? Values(Dictionary<string, string?>? map);
                bool TryGet(string? key, [NotNullWhen(true)] out string? value);
                [return: MaybeNull] T Default<T>([AllowNull] T value);
                [return: NotNullIfNotNull(nameof(value))] string? Echo(string? value);
                void Ensure([NotNull] ref string? value);
                [return: NotNull] string? Require(string? value);
                T? Pick<T, TKey>(TKey? key) where T : class? where TKey : notnull, IComparable<TKey>?;
                event EventHandler<string?>? Changed;
            }

            #nullable disable
            public interface ILegacy
            {
                string Name { get; set; }
                string Find(string key, out string value);
                List<string> Values(string[] keys);
            }
            #nullable restore

            public static class Usage
            {
                public static void Create()
                {
                    Simulacrum.Create<IService<string?>>();
                    Simulacrum.Create<ILegacy>();
                }
            }
            """);

        Assert.Empty(result.GeneratorDiagnostics);
        Assert.Empty(result.CompilationDiagnostics);
        var source = result.Sources["IServiceOfStringSimulacrum.g.cs"];
        Assert.Contains("bool global::Tests.IService<string?>.TryGet(string? key, [global::System.Diagnostics.CodeAnalysis.NotNullWhenAttribute(true)] out string? value)", source, StringComparison.Ordinal);
        Assert.Contains("[return: global::System.Diagnostics.CodeAnalysis.MaybeNullAttribute]", source, StringComparison.Ordinal);
        Assert.Contains("T global::Tests.IService<string?>.Default<T>([global::System.Diagnostics.CodeAnalysis.AllowNullAttribute] T value)", source, StringComparison.Ordinal);
    }

    [Fact]
    public void Generate_ExperimentalAndObsoleteMembers_CompileWithoutWarnings()
    {
        var result = GeneratorRunner.Run("""
            using System;
            using System.Diagnostics.CodeAnalysis;
            using Simulacra;

            namespace Tests;

            [Experimental("TEST001")]
            public sealed class Preview { }

            #pragma warning disable TEST001, CS0612, CS0618
            public interface IService
            {
                Preview Create(Preview template);
                [Experimental("TEST002")] void Try(int value);
                [Obsolete] void Old(int value);
                [Obsolete("Use New")] int Value { get; set; }
                [Obsolete] event EventHandler? Changed;
            }

            public static class Usage
            {
                public static IService Create() => Simulacrum.Create<IService>();
            }
            #pragma warning restore TEST001, CS0612, CS0618
            """);

        Assert.Empty(result.GeneratorDiagnostics);
        Assert.Empty(result.CompilationDiagnostics);
        Assert.All(result.Sources.Values, static source => Assert.Contains("// <auto-generated/>\n#pragma warning disable\n", source, StringComparison.Ordinal));
    }

    [Fact]
    public void Generate_NullableTypeParameterConstrainedToAClass_Compiles()
    {
        var result = GeneratorRunner.Run("""
            using System.Threading.Tasks;
            using Simulacra;

            namespace Tests;

            public class Template { }

            public interface IService
            {
                T? Get<T>() where T : Template;
                Task<T?> GetAsync<T>() where T : Template;
            }

            public static class Usage
            {
                public static IService Create() => Simulacrum.Create<IService>();
            }
            """);

        Assert.Empty(result.GeneratorDiagnostics);
        Assert.Empty(result.CompilationDiagnostics);
    }

    [Fact]
    public void Generate_Delegate_HasPublicInvoke()
    {
        var result = GeneratorRunner.Run("""
            using System;
            using Simulacra;

            namespace Tests;

            public delegate bool TryResolve(string key, out int value, params string[] tags);

            public static class Usage
            {
                public static void Create()
                {
                    Simulacrum.Create<TryResolve>();
                    Simulacrum.Create<Func<int, string?>>();
                }
            }
            """);

        Assert.Empty(result.GeneratorDiagnostics);
        Assert.Empty(result.CompilationDiagnostics);
        Assert.Contains("public bool Invoke(string key, out int value, params string[] tags)", result.Sources["TryResolveSimulacrum.g.cs"], StringComparison.Ordinal);
        Assert.Contains("public string? Invoke(int arg)", result.Sources["FuncOfInt32AndStringSimulacrum.g.cs"], StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("Simulacrum.Create<SealedService>()", "'Tests.SealedService' cannot be proxied because it is a sealed class, which only the isolation profiler can hook: reference Simulacra.Isolation and set the MSBuild property SimulacraIsolatedProxies to true")]
    [InlineData("Simulacrum.Create<Person>()", "'Tests.Person' cannot be proxied because it is a record")]
    [InlineData("Simulacrum.Create<IService, Func<int>>()", "a delegate type is proxied on its own")]
    [InlineData("Simulacrum.Create<IService, Service>()", "a class is proxied on its own")]
    public void Generate_UnsupportedType_ReportsItAtTheCall(string call, string reason)
    {
        var result = GeneratorRunner.Run($$"""
            using System;
            using Simulacra;

            namespace Tests;

            public interface IService { }
            public class Service { }
            public sealed class SealedService { }
            public record Person(string Name);

            public static class Usage
            {
                public static void Create() => {{call}};
            }
            """);

        var diagnostic = Assert.Single(result.GeneratorDiagnostics);
        Assert.Equal("SIMULACRA003", diagnostic.Id);
        Assert.Equal(Microsoft.CodeAnalysis.DiagnosticSeverity.Error, diagnostic.Severity);
        Assert.Contains(reason, diagnostic.GetMessage(CultureInfo.InvariantCulture), StringComparison.Ordinal);
        Assert.Contains(call, diagnostic.Location.SourceTree!.ToString().Substring(diagnostic.Location.SourceSpan.Start, diagnostic.Location.SourceSpan.Length), StringComparison.Ordinal);
        Assert.Empty(result.Sources);
    }

    [Fact]
    public void Generate_TypeParameterOfAMarkedFactory_ReportsNothingThere()
    {
        var result = GeneratorRunner.Run("""
            using Simulacra;

            namespace Tests;

            public static class Factory
            {
                [SimulacrumGenerator]
                public static T Make<T>() where T : class => Simulacrum.Create<T>();
            }
            """);

        Assert.Empty(result.GeneratorDiagnostics);
    }

    [Fact]
    public void Generate_MarkedFactory_ReportsUnsupportedTypesAtItsCallers()
    {
        var result = GeneratorRunner.Run("""
            using Simulacra;

            namespace Tests;

            public sealed class Service { }

            public static class Factory
            {
                [SimulacrumGenerator]
                public static T Make<T>() where T : class => Simulacrum.Create<T>();
            }

            public static class Usage
            {
                public static Service Create() => Factory.Make<Service>();
            }
            """);

        var diagnostic = Assert.Single(result.GeneratorDiagnostics);
        Assert.Equal("SIMULACRA003", diagnostic.Id);
        Assert.Contains("Factory.Make<Service>()", diagnostic.Location.SourceTree!.ToString().Substring(diagnostic.Location.SourceSpan.Start, diagnostic.Location.SourceSpan.Length), StringComparison.Ordinal);
    }

    [Theory]
    [InlineData(
        "public static class Helper { public static T Make<T>() where T : class => Simulacrum.Create<T>(); }",
        "'Simulacrum.Create<T>' is called with type parameter 'T' of 'Helper.Make<T>()', so no simulacrum is generated for its callers; mark 'Helper.Make<T>()' with [SimulacrumGenerator]")]
    [InlineData(
        "public static class Helper { public static object Make<T>() where T : class => Simulacrum.Create<IList<T>>(); }",
        "'Simulacrum.Create<System.Collections.Generic.IList<T>>' is called with type parameter 'T' of 'Helper.Make<T>()'")]
    [InlineData(
        "public static class Helper { public static object Make<T>() where T : class { return Local<T>(); static TItem Local<TItem>() where TItem : class => Simulacrum.Create<TItem>(); } }",
        "type parameter 'TItem' of 'Local<TItem>()'")]
    [InlineData(
        "public class Fixture<T> where T : class { public T Create() => Simulacrum.Create<T>(); }",
        "'Simulacrum.Create<T>' is called with type parameter 'T' of the generic type 'Fixture<T>', so no simulacrum can be generated for it")]
    public void Generate_TypeParameterOfAnUnmarkedMethodOrType_ReportsIt(string code, string message)
    {
        var result = GeneratorRunner.Run($$"""
            using System.Collections.Generic;
            using Simulacra;

            namespace Tests;

            {{code}}
            """);

        var diagnostic = Assert.Single(result.GeneratorDiagnostics);
        Assert.Equal("SIMULACRA004", diagnostic.Id);
        Assert.Equal(Microsoft.CodeAnalysis.DiagnosticSeverity.Error, diagnostic.Severity);
        Assert.Contains(message, diagnostic.GetMessage(CultureInfo.InvariantCulture), StringComparison.Ordinal);
        Assert.StartsWith("Simulacrum.Create<", diagnostic.Location.SourceTree!.ToString().Substring(diagnostic.Location.SourceSpan.Start), StringComparison.Ordinal);
    }

    [Fact]
    public void Generate_MarkedConstructor_GeneratesForItsCreations()
    {
        var result = GeneratorRunner.Run("""
            using Simulacra;

            namespace Tests;

            public interface IFirst { int Value(); }
            public interface ISecond { int Value(); }
            public sealed class Service { }

            public sealed class Fake<T> where T : class
            {
                [SimulacrumGenerator]
                public Fake() => Instance = Simulacrum.Create<T>();

                public T Instance { get; }
            }

            public static class Usage
            {
                public static void Create()
                {
                    _ = new Fake<IFirst>();
                    Fake<ISecond> second = new();
                    _ = new Fake<Service>();
                }
            }
            """);

        var diagnostic = Assert.Single(result.GeneratorDiagnostics);
        Assert.Equal("SIMULACRA003", diagnostic.Id);
        Assert.Equal("new Fake<Service>()", diagnostic.Location.SourceTree!.ToString().Substring(diagnostic.Location.SourceSpan.Start, diagnostic.Location.SourceSpan.Length));
        Assert.Equal(["IFirstSimulacrum.g.cs", "ISecondSimulacrum.g.cs", "SimulacraRegistration.g.cs"], result.Sources.Keys.Order());
    }

    [Theory]
    [InlineData(
        "public sealed class Fake<T> where T : class { [SimulacrumGenerator] public Fake() { } } public static class Helper { public static object Make<T>() where T : class => new Fake<T>(); }",
        "'new Fake<T>()' is called with type parameter 'T' of 'Helper.Make<T>()'")]
    [InlineData(
        "public sealed class Fake<T> where T : class { [SimulacrumGenerator] public Fake() { } } public class Fixture<T> where T : class { public object Create() => new Fake<T>(); }",
        "type parameter 'T' of the generic type 'Fixture<T>'")]
    public void Generate_CreationWithAnUnmarkedTypeParameter_ReportsIt(string code, string message)
    {
        var result = GeneratorRunner.Run($$"""
            using Simulacra;

            namespace Tests;

            {{code}}
            """);

        var diagnostic = Assert.Single(result.GeneratorDiagnostics);
        Assert.Equal("SIMULACRA004", diagnostic.Id);
        Assert.Contains(message, diagnostic.GetMessage(CultureInfo.InvariantCulture), StringComparison.Ordinal);
        Assert.StartsWith("new Fake<T>()", diagnostic.Location.SourceTree!.ToString().Substring(diagnostic.Location.SourceSpan.Start), StringComparison.Ordinal);
    }

    [Fact]
    public void Generate_TypeParameterOfATypeWhoseConstructorsAreMarked_ReportsNothingThere()
    {
        var result = GeneratorRunner.Run("""
            using Simulacra;

            namespace Tests;

            public interface IService { }

            public sealed class Fake<T> where T : class
            {
                [SimulacrumGenerator]
                public Fake() { }
            }

            public sealed class Fixture<T> where T : class
            {
                [SimulacrumGenerator]
                public Fixture() => Fake = new Fake<T>();

                public Fake<T> Fake { get; }
            }

            public static class Usage
            {
                public static void Create() => _ = new Fixture<IService>();
            }
            """);

        Assert.Empty(result.GeneratorDiagnostics);
        Assert.Contains("IServiceSimulacrum.g.cs", result.Sources.Keys);
    }

    [Fact]
    public void Generate_InternalInterface_Compiles()
    {
        var result = GeneratorRunner.Run("""
            using Simulacra;

            namespace Tests;

            internal interface IInternal
            {
                string? Name { get; set; }
            }

            internal static class Usage
            {
                public static IInternal Create() => Simulacrum.Create<IInternal>();
            }
            """);

        Assert.Empty(result.GeneratorDiagnostics);
        Assert.Empty(result.CompilationDiagnostics);
    }

    [Fact]
    public void Generate_Class_DerivesAndOverridesWhatItHandles()
    {
        var result = GeneratorRunner.Run("""
            using System;
            using System.Collections.Generic;
            using Simulacra;

            namespace Tests;

            public abstract class Base<TItem>
            {
                public virtual TItem? First(IEnumerable<TItem> items) => default;
                public virtual void Sealed() { }
            }

            public abstract class Repository : Base<string>
            {
                protected Repository(string connection, in int retries, params string[] tags) { }
                public Repository(dynamic value) { }

                public abstract int Load(int id);
                public virtual T Echo<T>(T value) where T : class => value;
                public sealed override void Sealed() { }
                public int NonVirtual() => 0;
                protected virtual int ProtectedVirtual() => 0;
                protected abstract int ProtectedAbstract();
                protected internal abstract int ProtectedInternalAbstract();
                public override string ToString() => "repository";
                public virtual Span<int> Spans() => default;

                public virtual string? Title { get; init; }
                public virtual string Code { get; protected set; } = "";
                public abstract string Abstract { get; protected set; }
                public virtual event EventHandler? Changed { add { } remove { } }
            }

            public static class Usage
            {
                public static void Create()
                {
                    _ = Simulacrum.Create<Repository>(new SimulacrumConstructor("M:Tests.Repository.#ctor(System.Object)", [1]));
                }
            }
            """);

        Assert.Empty(result.GeneratorDiagnostics);
        Assert.Empty(result.CompilationDiagnostics);
        var source = result.Sources["RepositorySimulacrum.g.cs"];
        Assert.Contains("internal sealed class RepositorySimulacrum : global::Tests.Repository, global::Simulacra.ISimulacrum", source, StringComparison.Ordinal);
        Assert.Contains(": base(connection, in retries, tags)", source, StringComparison.Ordinal);
        Assert.Contains("private RepositorySimulacrum(object value)", source, StringComparison.Ordinal);
        Assert.Contains("public override int Load(int id)", source, StringComparison.Ordinal);
        Assert.Contains("public override T Echo<T>(T value) where T : class", source, StringComparison.Ordinal);
        Assert.Contains("public override string? First(global::System.Collections.Generic.IEnumerable<string> items)", source, StringComparison.Ordinal);
        Assert.Contains("protected override int ProtectedAbstract()", source, StringComparison.Ordinal);
        Assert.Contains("protected internal override int ProtectedInternalAbstract()", source, StringComparison.Ordinal);
        Assert.Contains("public override string? Title", source, StringComparison.Ordinal);
        Assert.Contains("            init", source, StringComparison.Ordinal);
        Assert.Contains("protected set", source, StringComparison.Ordinal);
        Assert.Contains("public override event global::System.EventHandler? Changed", source, StringComparison.Ordinal);
        Assert.Contains("GetDeclaredMethod(typeof(global::Tests.Base<string>), \"First\"", source, StringComparison.Ordinal);
        Assert.DoesNotContain("Sealed()", source, StringComparison.Ordinal);
        Assert.DoesNotContain("NonVirtual", source, StringComparison.Ordinal);
        Assert.DoesNotContain("ProtectedVirtual", source, StringComparison.Ordinal);
        Assert.DoesNotContain("ToString", source, StringComparison.Ordinal);
        Assert.DoesNotContain("Spans", source, StringComparison.Ordinal);
        Assert.Contains("RepositorySimulacrum.Create);", result.Sources["SimulacraRegistration.g.cs"], StringComparison.Ordinal);
    }

    [Fact]
    public void Generate_AbstractClassMemberThatCannotBeSimulated_ReportsIt()
    {
        var result = GeneratorRunner.Run("""
            using System;
            using Simulacra;

            namespace Tests;

            public abstract class Service
            {
                public abstract Span<int> Spans();
            }

            public static class Usage
            {
                public static void Create() => Simulacrum.Create<Service>(new SimulacrumConstructor("M:Tests.Service.#ctor", []));
            }
            """);

        var diagnostic = Assert.Single(result.GeneratorDiagnostics);
        Assert.Equal("SIMULACRA001", diagnostic.Id);
        Assert.Empty(result.Sources);
    }

    [Theory]
    [InlineData("Simulacrum.Create<PrivateOnly>()", "SIMULACRA005", "use an interface it implements instead, such as 'Tests.IService'")]
    [InlineData("Simulacrum.Create<Named>(new SimulacrumConstructor(\"x\", []))", "SIMULACRA005", "give it a public or protected constructor")]
    [InlineData("Simulacrum.Create<Arguments>()", "SIMULACRA006", "'Tests.Arguments' at 'Simulacrum.Create<Arguments>()'")]
    [InlineData("Simulacrum.Create<Parameterless>()", "SIMULACRA006", "a class is created by choosing one of its constructors, its parameterless one included, as in Simulacrum.Create<Parameterless>(constructor, ...)")]
    [InlineData("Factory.Make<Parameterless>()", "SIMULACRA006", "'Factory.Make<Parameterless>()'")]
    public void Generate_ClassWithoutAConstructorToCall_ReportsItAtTheCall(string call, string id, string message)
    {
        var result = GeneratorRunner.Run($$"""
            using Simulacra;

            namespace Tests;

            public interface IService { }
            public class PrivateOnly : IService { private PrivateOnly() { } }
            public class Named { internal Named(ref int value) { } }
            public class Arguments { public Arguments(string name) { } }
            public class Parameterless { }

            public static class Factory
            {
                [SimulacrumGenerator]
                public static T Make<T>() where T : class => Simulacrum.Create<T>();
            }

            public static class Usage
            {
                public static void Create() => _ = {{call}};
            }
            """);

        var diagnostic = Assert.Single(result.GeneratorDiagnostics);
        Assert.Equal(id, diagnostic.Id);
        Assert.Equal(Microsoft.CodeAnalysis.DiagnosticSeverity.Error, diagnostic.Severity);
        Assert.Contains(message, diagnostic.GetMessage(CultureInfo.InvariantCulture), StringComparison.Ordinal);
        Assert.Empty(result.Sources);
    }

    [Fact]
    public void Generate_ClassWithConstructorArguments_HasAFactoryCaseForEachConstructor()
    {
        var result = GeneratorRunner.Run("""
            using Simulacra;

            namespace Tests;

            public class Arguments { public Arguments(string name) { } }

            public static class Usage
            {
                public static Arguments Create() => Simulacrum.Create<Arguments>(new SimulacrumConstructor("M:Tests.Arguments.#ctor(System.String)", ["a"]));
            }
            """);

        Assert.Empty(result.GeneratorDiagnostics);
        Assert.Empty(result.CompilationDiagnostics);
        Assert.Contains("case \"M:Tests.Arguments.#ctor(System.String)\":", result.Sources["ArgumentsSimulacrum.g.cs"], StringComparison.Ordinal);
    }
}
