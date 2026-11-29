using System.Collections.Concurrent;
using System.Diagnostics;
using System.Linq.Expressions;
using System.Reflection;

namespace Simulacra.Isolation;

// The test running in the current flow, as far as a test framework tells: Microsoft.Testing.Platform's test span
// (see TestSpan), or xUnit v3's TestContext.Current, read by reflection so no xUnit package is referenced. The xUnit
// part goes once xUnit runs its tests through the platform's TestExecution API.
// Test, Class and Collection are opaque keys to compare; Name is for messages. Outside a test, xUnit still gives the
// class or collection a fixture is created for.
internal readonly record struct RunningTest(object? Test, string? Name, object? Class, object? Collection)
{
    private static readonly ConcurrentDictionary<(Type Type, string Name), Func<object, object?>?> _getters = new();
    private static readonly Lazy<Func<object?>?> _xunitContext = new(static () =>
        Type.GetType("Xunit.TestContext, xunit.v3.core", throwOnError: false)?.GetProperty("Current", BindingFlags.Public | BindingFlags.Static) is { } current
            ? Expression.Lambda<Func<object?>>(Expression.Convert(Expression.Property(null, current), typeof(object))).Compile()
            : null);

    public static RunningTest Current
    {
        get
        {
            if (TestSpan.Current is { } span)
            {
                return FromSpan(span);
            }

            return _xunitContext.Value?.Invoke() is { } context ? FromXunit(context) : default;
        }
    }

    // What a scope created now is tied to: the test, else what a fixture is created for
    public object? Key => Test ?? Class ?? Collection;

    // Whether the running test is the one a scope was created in, or one of the class or collection it was created for.
    // Runs on every call of an intercepted static, so it only reads what it compares.
    public static bool IsCurrentIn(RunningTest scope)
    {
        if (TestSpan.Current is { } span)
        {
            return ReferenceEquals(span, scope.Test);
        }

        if (scope.Key is null || _xunitContext.Value?.Invoke() is not { } context)
        {
            return false;
        }

        return scope.Test is not null
            ? Equals(Get(Get(context, "Test"), "UniqueID"), scope.Test)
            : scope.Class is not null
                ? Equals(Get(Get(context, "TestClass"), "UniqueID"), scope.Class)
                : Equals(Get(Get(context, "TestCollection"), "UniqueID"), scope.Collection);
    }

    private static RunningTest FromSpan(Activity span)
        => new(span, span.GetTagItem(TestSpan.TestNameTag) as string, null, null);

    private static RunningTest FromXunit(object context)
    {
        var test = Get(context, "Test");
        return new RunningTest(
            Get(test, "UniqueID"),
            Get(test, "TestDisplayName") as string,
            Get(Get(context, "TestClass"), "UniqueID"),
            Get(Get(context, "TestCollection"), "UniqueID"));
    }

    private static object? Get(object? instance, string name)
        => instance is null ? null : _getters.GetOrAdd((instance.GetType(), name), static key => Compile(key.Type, key.Name))?.Invoke(instance);

    private static Func<object, object?>? Compile(Type type, string name)
    {
        if (type.GetProperty(name) is not { } property)
        {
            return null;
        }

        var instance = Expression.Parameter(typeof(object));
        return Expression.Lambda<Func<object, object?>>(Expression.Convert(Expression.Property(Expression.Convert(instance, type), property), typeof(object)), instance).Compile();
    }
}
