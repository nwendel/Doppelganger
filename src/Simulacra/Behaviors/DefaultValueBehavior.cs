using System.Collections;
using System.Diagnostics.CodeAnalysis;
using System.Reflection;

namespace Simulacra.Behaviors;

/// <summary>
/// Handles every invocation by returning the default value of its return type, and of its <c>out</c> parameters.
/// Tasks are returned completed, with a default result, and collections empty rather than null, as Moq does:
/// arrays, the collection interfaces of <c>System.Collections</c> and <c>System.Collections.Generic</c>,
/// <see cref="IAsyncEnumerable{T}"/>, <see cref="IQueryable{T}"/>, and the concrete collections of
/// <c>System.Collections.Generic</c> and <c>System.Collections.ObjectModel</c>. Mutable collections are new on every call.
/// Usually placed last in the pipeline so it catches whatever earlier behaviors did not handle.
/// </summary>
public sealed class DefaultValueBehavior : ISimulacrumBehavior
{
    private static readonly MethodInfo _fromResult = typeof(Task).GetMethod(nameof(Task.FromResult))!;
    private static readonly MethodInfo _emptyArray = typeof(Array).GetMethod(nameof(Array.Empty))!;
    private static readonly MethodInfo _emptyQueryable = typeof(DefaultValueBehavior).GetMethod(nameof(EmptyQueryable), BindingFlags.NonPublic | BindingFlags.Static)!;

    public bool AppliesTo(IMethodInvocation invocation) => true;

    public IMethodReturn Execute(IMethodInvocation invocation, ExecuteNext next)
    {
        ArgumentNullException.ThrowIfNull(invocation);

        var parameters = invocation.Method.GetParameters();
        var arguments = invocation.Arguments.ToArray();
        for (var i = 0; i < parameters.Length; i++)
        {
            if (parameters[i].IsOut)
            {
                arguments[i] = GetDefault(parameters[i].ParameterType.GetElementType()!);
            }
        }

        return invocation.CreateValueReturn(GetDefault(invocation.Method.ReturnType), arguments);
    }

    private static object? GetDefault(Type type)
    {
        if (type == typeof(void) || type == typeof(string))
        {
            return null;
        }

        // Completed tasks rather than null, so async members can be awaited
        if (type == typeof(Task))
        {
            return Task.CompletedTask;
        }

        if (type == typeof(ValueTask))
        {
            return default(ValueTask);
        }

        if (type.IsArray)
        {
            var element = type.GetElementType()!;
            return type.GetArrayRank() == 1 && type == element.MakeArrayType()
                ? _emptyArray.MakeGenericMethod(element).Invoke(null, null)
                : Array.CreateInstance(element, new int[type.GetArrayRank()]);
        }

        if (type.IsGenericType)
        {
            var definition = type.GetGenericTypeDefinition();
            var arguments = type.GetGenericArguments();
            if (definition == typeof(Task<>))
            {
                return _fromResult.MakeGenericMethod(arguments[0]).Invoke(null, [GetDefault(arguments[0])]);
            }

            if (definition == typeof(ValueTask<>))
            {
                return type.GetConstructor([arguments[0]])!.Invoke([GetDefault(arguments[0])]);
            }

            if (GetEmptyCollection(type, definition, arguments) is { } collection)
            {
                return collection;
            }
        }

        if (type == typeof(IEnumerable))
        {
            return Array.Empty<object>();
        }

        if (type == typeof(ICollection) || type == typeof(IList))
        {
            return new List<object?>();
        }

        if (type == typeof(IQueryable))
        {
            return EmptyQueryable<object>();
        }

        return type.IsValueType && Nullable.GetUnderlyingType(type) is null
            ? Activator.CreateInstance(type)
            : null;
    }

    private static object? GetEmptyCollection(Type type, Type definition, Type[] arguments)
    {
        // Read-only views share one empty array; anything that can be changed is new on every call
        if (definition == typeof(IEnumerable<>) || definition == typeof(IReadOnlyCollection<>) || definition == typeof(IReadOnlyList<>))
        {
            return _emptyArray.MakeGenericMethod(arguments[0]).Invoke(null, null);
        }

        if (definition == typeof(ICollection<>) || definition == typeof(IList<>))
        {
            return Activator.CreateInstance(typeof(List<>).MakeGenericType(arguments));
        }

        if (definition == typeof(ISet<>) || definition == typeof(IReadOnlySet<>))
        {
            return Activator.CreateInstance(typeof(HashSet<>).MakeGenericType(arguments));
        }

        if (definition == typeof(IDictionary<,>) || definition == typeof(IReadOnlyDictionary<,>))
        {
            return Activator.CreateInstance(typeof(Dictionary<,>).MakeGenericType(arguments));
        }

        if (definition == typeof(IAsyncEnumerable<>))
        {
            return Activator.CreateInstance(typeof(EmptyAsyncEnumerable<>).MakeGenericType(arguments));
        }

        if (definition == typeof(IQueryable<>))
        {
            return _emptyQueryable.MakeGenericMethod(arguments).Invoke(null, null);
        }

        if (type is { IsClass: true, IsAbstract: false }
            && type.Namespace is "System.Collections.Generic" or "System.Collections.ObjectModel"
            && typeof(IEnumerable).IsAssignableFrom(type)
            && type.GetConstructor(Type.EmptyTypes) is { } constructor)
        {
            return constructor.Invoke(null);
        }

        return null;
    }

    private static IQueryable<T> EmptyQueryable<T>() => Array.Empty<T>().AsQueryable();

    [SuppressMessage("Performance", "CA1812:Avoid uninstantiated internal classes", Justification = "Created through reflection for each element type.")]
    private sealed class EmptyAsyncEnumerable<T> : IAsyncEnumerable<T>, IAsyncEnumerator<T>
    {
        public T Current => default!;

        public IAsyncEnumerator<T> GetAsyncEnumerator(CancellationToken cancellationToken = default) => this;

        public ValueTask<bool> MoveNextAsync() => new(false);

        public ValueTask DisposeAsync() => default;
    }
}
