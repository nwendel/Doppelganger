using System.Globalization;

namespace Simulacra.Generator.Tests;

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
}
