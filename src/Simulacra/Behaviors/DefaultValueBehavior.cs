namespace Simulacra.Behaviors;

/// <summary>
/// Handles every invocation by returning the default value of its return type, and of its <c>out</c> parameters.
/// Tasks are returned completed, with a default result.
/// Usually placed last in the pipeline so it catches whatever earlier behaviors did not handle.
/// </summary>
public sealed class DefaultValueBehavior : ISimulacrumBehavior
{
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
        if (type == typeof(void))
        {
            return null;
        }

        // Completed tasks rather than null, so async members can be awaited
        if (type == typeof(Task))
        {
            return Task.CompletedTask;
        }

        if (type.IsGenericType && type.GetGenericTypeDefinition() == typeof(Task<>))
        {
            var resultType = type.GetGenericArguments()[0];
            return _fromResult.MakeGenericMethod(resultType).Invoke(null, [GetDefault(resultType)]);
        }

        return type.IsValueType && Nullable.GetUnderlyingType(type) is null
            ? Activator.CreateInstance(type)
            : null;
    }

    private static readonly System.Reflection.MethodInfo _fromResult = typeof(Task).GetMethod(nameof(Task.FromResult))!;
}
