using System.Globalization;

namespace Mimics.Generator.Tests;

public class MimicsGeneratorTests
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
    public void Generate_CallSite_GeneratesMimicAndRegistration()
    {
        var result = GeneratorRunner.Run("""
            using Mimics;

            namespace Tests;

            public interface IService
            {
                int Run(string value);
            }

            public static class Usage
            {
                public static IService Create() => Mimic.Create<IService>();
            }
            """);

        Assert.Empty(result.GeneratorDiagnostics);
        Assert.Empty(result.CompilationDiagnostics);
        Assert.Equal(["IServiceMimic.g.cs", "MimicsRegistration.g.cs"], result.Sources.Keys.Order());
        Assert.Contains("int global::Tests.IService.Run(string value)", result.Sources["IServiceMimic.g.cs"], StringComparison.Ordinal);
    }

    [Fact]
    public void Generate_SameSetFromSeveralCallSites_GeneratesOneMimic()
    {
        var result = GeneratorRunner.Run("""
            using Mimics;

            namespace Tests;

            public interface IA { }
            public interface IB { }

            public static class Usage
            {
                public static void Create()
                {
                    Mimic.Create<IA, IB>();
                    Mimic.Create<IB, IA>();
                    Mimic.Create<IA, IB>();
                }
            }
            """);

        Assert.Empty(result.CompilationDiagnostics);
        Assert.Equal(["IAIBMimic.g.cs", "MimicsRegistration.g.cs"], result.Sources.Keys.Order());
    }

    [Fact]
    public void Generate_CustomFactory_GeneratesForOuterCallSiteOnly()
    {
        var result = GeneratorRunner.Run("""
            using Mimics;

            namespace Tests;

            public interface IService { }

            public static class Stub
            {
                [MimicGenerator]
                public static T Of<T>() where T : class => Mimic.Create<T>();
            }

            public static class Usage
            {
                public static IService Create() => Stub.Of<IService>();
            }
            """);

        Assert.Empty(result.GeneratorDiagnostics);
        Assert.Empty(result.CompilationDiagnostics);
        Assert.Equal(["IServiceMimic.g.cs", "MimicsRegistration.g.cs"], result.Sources.Keys.Order());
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
            using Mimics;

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
                        Mimic.Create<First.IService>();
                        Mimic.Create<Second.IService>();
                    }
                }
            }
            """);

        Assert.Empty(result.CompilationDiagnostics);
        Assert.Equal(["IServiceMimic.g.cs", "IServiceMimic2.g.cs", "MimicsRegistration.g.cs"], result.Sources.Keys.Order());
    }

    [Fact]
    public void Generate_RefStructParameter_ReportsUnsupportedMember()
    {
        var result = GeneratorRunner.Run("""
            using System;
            using Mimics;

            namespace Tests;

            public interface IService
            {
                void Write(ReadOnlySpan<byte> data);
            }

            public static class Usage
            {
                public static IService Create() => Mimic.Create<IService>();
            }
            """);

        var diagnostic = Assert.Single(result.GeneratorDiagnostics);
        Assert.Equal("MIMICS001", diagnostic.Id);
        Assert.Contains("Write", diagnostic.GetMessage(CultureInfo.InvariantCulture), StringComparison.Ordinal);
        Assert.Empty(result.Sources);
    }

    [Fact]
    public void Generate_RefReturn_ReportsUnsupportedMember()
    {
        var result = GeneratorRunner.Run("""
            using Mimics;

            namespace Tests;

            public interface IService
            {
                ref int Value();
            }

            public static class Usage
            {
                public static IService Create() => Mimic.Create<IService>();
            }
            """);

        Assert.Equal("MIMICS001", Assert.Single(result.GeneratorDiagnostics).Id);
    }

    [Fact]
    public void Generate_PrivateNestedInterface_ReportsInaccessible()
    {
        var result = GeneratorRunner.Run("""
            using Mimics;

            namespace Tests;

            public class Outer
            {
                private interface IHidden { }

                public static object Create() => Mimic.Create<IHidden>();
            }
            """);

        Assert.Equal("MIMICS002", Assert.Single(result.GeneratorDiagnostics).Id);
        Assert.Empty(result.Sources);
    }

    [Fact]
    public void Generate_InternalInterface_Compiles()
    {
        var result = GeneratorRunner.Run("""
            using Mimics;

            namespace Tests;

            internal interface IInternal
            {
                string? Name { get; set; }
            }

            internal static class Usage
            {
                public static IInternal Create() => Mimic.Create<IInternal>();
            }
            """);

        Assert.Empty(result.GeneratorDiagnostics);
        Assert.Empty(result.CompilationDiagnostics);
    }
}
