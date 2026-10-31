using System.Runtime.ExceptionServices;

namespace Simulacra;

/// <summary>
/// Helpers used by generated simulacra to unpack an <see cref="IMethodReturn"/>.
/// </summary>
public static class MethodReturnExtensions
{
    /// <summary>
    /// Throws the exception of the return, if it has one, preserving its stack trace.
    /// </summary>
    public static IMethodReturn ThrowIfException(this IMethodReturn methodReturn)
    {
        ArgumentNullException.ThrowIfNull(methodReturn);

        if (methodReturn.Exception is { } exception)
        {
            ExceptionDispatchInfo.Throw(exception);
        }

        return methodReturn;
    }

    public static T GetReturnValue<T>(this IMethodReturn methodReturn)
    {
        ArgumentNullException.ThrowIfNull(methodReturn);

        return Convert<T>(methodReturn.ReturnValue, "return value");
    }

    public static T GetArgument<T>(this IMethodReturn methodReturn, int index)
    {
        ArgumentNullException.ThrowIfNull(methodReturn);

        return Convert<T>(methodReturn.Arguments[index], $"argument {index}");
    }

    private static T Convert<T>(object? value, string what)
    {
        if (value is T typed)
        {
            return typed;
        }

        if (value is null && default(T) is null)
        {
            return default!;
        }

        throw new InvalidCastException($"The {what} is {value?.GetType().FullName ?? "null"}, which is not assignable to {typeof(T).FullName}");
    }
}
