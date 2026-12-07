namespace Simulacra.Tests;

// Ends a pipeline with the default of the return type and of out parameters, tasks completed
internal sealed class DefaultBehavior : ISimulacrumBehavior
{
    public bool AppliesTo(IMethodInvocation invocation) => true;

    public IMethodReturn Execute(IMethodInvocation invocation, ExecuteNext next)
    {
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
        if (type == typeof(Task))
        {
            return Task.CompletedTask;
        }

        if (type.IsGenericType && type.GetGenericTypeDefinition() == typeof(Task<>))
        {
            var result = type.GetGenericArguments()[0];
            return typeof(Task).GetMethod(nameof(Task.FromResult))!.MakeGenericMethod(result).Invoke(null, [GetDefault(result)]);
        }

        return type.IsValueType && type != typeof(void) && Nullable.GetUnderlyingType(type) is null ? Activator.CreateInstance(type) : null;
    }
}
