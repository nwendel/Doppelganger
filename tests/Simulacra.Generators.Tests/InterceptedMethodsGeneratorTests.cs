namespace Simulacra.Generators.Tests;

public class InterceptedMethodsGeneratorTests
{
    // Simulacra.Isolation, as far as the generator can tell
    private const string _isolation = """

        namespace Simulacra.Isolation
        {
            public static class SimulacrumHooks
            {
                public static void Intercept(System.Reflection.MethodInfo method, System.Type[] attributeTypes)
                {
                }
            }
        }
        """;

    private const string _attributes = """

        namespace Tests
        {
            [Simulacra.SimulacrumGenerator]
            public sealed class CountAttribute : System.Attribute, Simulacra.ISimulacrumBehavior
            {
                public bool AppliesTo(Simulacra.IMethodInvocation invocation) => true;

                public Simulacra.IMethodReturn Execute(Simulacra.IMethodInvocation invocation, Simulacra.ExecuteNext next) => next(invocation);
            }

            public sealed class LogAttribute : CountBaseAttribute
            {
            }

            [Simulacra.SimulacrumGenerator]
            public abstract class CountBaseAttribute : System.Attribute, Simulacra.ISimulacrumBehavior
            {
                public bool AppliesTo(Simulacra.IMethodInvocation invocation) => true;

                public Simulacra.IMethodReturn Execute(Simulacra.IMethodInvocation invocation, Simulacra.ExecuteNext next) => next(invocation);
            }

            [Simulacra.SimulacrumGenerator]
            public sealed class NotABehaviorAttribute : System.Attribute
            {
            }

            public sealed class PlainAttribute : System.Attribute
            {
            }
        }
        """;

    [Fact]
    public void Generate_MarkedAttributes_InterceptEachMethodInAModuleInitializer()
    {
        var result = Run("""
            public class Service
            {
                [Count]
                public static int Square(int value) => value * value;

                [Count, Log]
                public string Describe(ref int value, out string text) => text = value.ToString();

                [Count]
                public T Echo<T>(System.Collections.Generic.List<T> values) => values[0];

                private sealed class Hidden
                {
                    [Count]
                    private int Run() => 1;
                }
            }
            """);

        Assert.Empty(result.GeneratorDiagnostics);
        Assert.Empty(result.CompilationDiagnostics);
        var source = result.Sources["SimulacraInterception.g.cs"];
        Assert.Contains("GetInterceptedMethod(typeof(global::Tests.Service), \"Square\", 0, [typeof(int)]), [typeof(global::Tests.CountAttribute)]);", source, StringComparison.Ordinal);
        Assert.Contains("GetInterceptedMethod(typeof(global::Tests.Service), \"Describe\", 0, [typeof(int).MakeByRefType(), typeof(string).MakeByRefType()]), [typeof(global::Tests.CountAttribute), typeof(global::Tests.LogAttribute)]);", source, StringComparison.Ordinal);
        Assert.Contains("\"Echo\", 1, [typeof(global::System.Collections.Generic.List<>).MakeGenericType(global::System.Type.MakeGenericMethodParameter(0))]", source, StringComparison.Ordinal);
        Assert.Contains("typeof(global::Tests.Service).GetNestedType(\"Hidden\", global::System.Reflection.BindingFlags.Public | global::System.Reflection.BindingFlags.NonPublic)!, \"Run\"", source, StringComparison.Ordinal);
    }

    [Fact]
    public void Generate_MethodsOfGenericTypes_FindThemOnTheDefinition()
    {
        var result = Run("""
            public class Cache<T>
            {
                [Count]
                public T Load(T[] keys, System.Collections.Generic.List<T> values) => keys[0];

                [Count]
                public static System.Collections.Generic.KeyValuePair<T, U> Pair<U>(T key, U value) => new(key, value);

                public class Entry<V>
                {
                    [Count]
                    public V Read(T key, V value) => value;
                }

                private sealed class Hidden
                {
                    [Count]
                    private int Run(T key) => 1;
                }
            }
            """);

        Assert.Empty(result.GeneratorDiagnostics);
        Assert.Empty(result.CompilationDiagnostics);
        var source = result.Sources["SimulacraInterception.g.cs"];
        Assert.Contains("GetInterceptedMethod(typeof(global::Tests.Cache<>), \"Load\", 0, [typeof(global::Tests.Cache<>).GetGenericArguments()[0].MakeArrayType(), typeof(global::System.Collections.Generic.List<>).MakeGenericType(typeof(global::Tests.Cache<>).GetGenericArguments()[0])]), [typeof(global::Tests.CountAttribute)]);", source, StringComparison.Ordinal);
        Assert.Contains("\"Pair\", 1, [typeof(global::Tests.Cache<>).GetGenericArguments()[0], global::System.Type.MakeGenericMethodParameter(0)]", source, StringComparison.Ordinal);
        Assert.Contains("GetInterceptedMethod(typeof(global::Tests.Cache<>.Entry<>), \"Read\", 0, [typeof(global::Tests.Cache<>.Entry<>).GetGenericArguments()[0], typeof(global::Tests.Cache<>.Entry<>).GetGenericArguments()[1]])", source, StringComparison.Ordinal);
        Assert.Contains("typeof(global::Tests.Cache<>).GetNestedType(\"Hidden\", global::System.Reflection.BindingFlags.Public | global::System.Reflection.BindingFlags.NonPublic)!.GetGenericArguments()[0]", source, StringComparison.Ordinal);
    }

    [Fact]
    public void Generate_UnmarkedAttribute_GeneratesNothing()
    {
        var result = Run("""
            public class Service
            {
                [Plain]
                public int Run() => 1;
            }
            """);

        Assert.Empty(result.GeneratorDiagnostics);
        Assert.Empty(result.Sources);
    }

    [Fact]
    public void Generate_AttributeIsNotABehavior_ReportsIt()
    {
        var result = Run("""
            public class Service
            {
                [NotABehavior]
                public int Run() => 1;
            }
            """);

        var diagnostic = Assert.Single(result.GeneratorDiagnostics);
        Assert.Equal("SIMULACRA007", diagnostic.Id);
        Assert.Empty(result.Sources);
    }

    [Fact]
    public void Generate_WithoutIsolation_ReportsIt()
    {
        const string service = """
            public class Service
            {
                [Count]
                public int Run() => 1;
            }
            """;

        var result = Run(service, isolation: false);

        var diagnostic = Assert.Single(result.GeneratorDiagnostics);
        Assert.Equal("SIMULACRA008", diagnostic.Id);
        Assert.Contains("Simulacra.Isolation", diagnostic.GetMessage(System.Globalization.CultureInfo.InvariantCulture), StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("public abstract class Service { [Count] public abstract int Run(); }", "no body")]
    [InlineData("public class Service { [Count] public int Run(System.Span<int> values) => 1; }", "ref structs")]
    [InlineData("public class Service { public int Run() { [Count] static int Local() => 1; return Local(); } }", "local functions")]
    public void Generate_MethodThatCantBeIntercepted_ReportsWhy(string service, string reason)
    {
        var result = Run(service);

        var diagnostic = Assert.Single(result.GeneratorDiagnostics);
        Assert.Equal("SIMULACRA009", diagnostic.Id);
        Assert.Contains(reason, diagnostic.GetMessage(System.Globalization.CultureInfo.InvariantCulture), StringComparison.Ordinal);
    }

    private static GeneratorResult Run(string declarations, bool isolation = true)
        => GeneratorRunner.Run("namespace Tests\n{\n" + declarations + "\n}\n" + _attributes + (isolation ? _isolation : string.Empty));
}
