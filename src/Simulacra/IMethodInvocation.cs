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
    /// The object the method was called on: the simulacrum itself, or for a method intercepted through an attribute
    /// marked <see cref="SimulacrumGeneratorAttribute"/>, the instance it was called on, or null for a static method.
    /// </summary>
    object? Instance => Target;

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

    /// <summary>
    /// Whether <see cref="CallOriginal"/> can run the class's own implementation: a call of a class member that has
    /// one, made on a simulacrum that derives from the class or on an instance the isolation profiler hooks. Interface
    /// members, abstract members and generic or by-reference members of a derived simulacrum have none.
    /// </summary>
    bool CanCallOriginal => false;

    /// <summary>
    /// Runs the class's own implementation of the member with the current arguments, and returns its result, or the
    /// exception it threw. Throws <see cref="NotSupportedException"/> when <see cref="CanCallOriginal"/> is false.
    /// </summary>
    IMethodReturn CallOriginal() => throw new NotSupportedException($"{Method.Name} has no original implementation to call.");
}
