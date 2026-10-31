using System.Reflection;

namespace Simulacra;

/// <summary>
/// A call made on a simulacrum.
/// </summary>
public interface IMethodInvocation
{
    /// <summary>
    /// The simulacrum the call was made on.
    /// </summary>
    ISimulacrum Target { get; }

    /// <summary>
    /// The interface method that was called. Property and event accessors are reported as their accessor methods,
    /// and generic methods are reported closed over the type arguments of the call.
    /// </summary>
    MethodInfo Method { get; }

    /// <summary>
    /// The argument values, in parameter order. For <c>out</c> parameters this is the value the caller's variable held
    /// when the call was made, which is the type's default unless the variable was assigned before.
    /// </summary>
    IReadOnlyList<object?> Arguments { get; }

    /// <summary>
    /// Creates a successful return with the current argument values as outputs.
    /// </summary>
    IMethodReturn CreateValueReturn(object? returnValue);

    /// <summary>
    /// Creates a successful return with the given argument values as outputs, used for <c>ref</c> and <c>out</c> parameters.
    /// </summary>
    IMethodReturn CreateValueReturn(object? returnValue, object?[] arguments);

    /// <summary>
    /// Creates a return that makes the call throw <paramref name="exception"/>.
    /// </summary>
    IMethodReturn CreateExceptionReturn(Exception exception);
}
