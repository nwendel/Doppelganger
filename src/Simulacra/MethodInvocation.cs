using System.Reflection;

namespace Simulacra;

/// <summary>
/// Default implementation of <see cref="IMethodInvocation"/>, created by generated simulacra.
/// </summary>
public sealed class MethodInvocation : IMethodInvocation
{
    private readonly object?[] _arguments;

    public MethodInvocation(ISimulacrum target, MethodInfo method, object?[] arguments)
    {
        ArgumentNullException.ThrowIfNull(target);
        ArgumentNullException.ThrowIfNull(method);
        ArgumentNullException.ThrowIfNull(arguments);

        Target = target;
        Method = method;
        _arguments = arguments;
    }

    public ISimulacrum Target { get; }

    public MethodInfo Method { get; }

    public IReadOnlyList<object?> Arguments => _arguments;

    public IMethodReturn CreateValueReturn(object? returnValue)
        => new MethodReturn(returnValue, null, (object?[])_arguments.Clone());

    public IMethodReturn CreateValueReturn(object? returnValue, object?[] arguments)
    {
        ArgumentNullException.ThrowIfNull(arguments);
        if (arguments.Length != _arguments.Length)
        {
            throw new ArgumentException($"Expected {_arguments.Length} arguments for {Method.Name} but got {arguments.Length}", nameof(arguments));
        }

        return new MethodReturn(returnValue, null, arguments);
    }

    public IMethodReturn CreateExceptionReturn(Exception exception)
    {
        ArgumentNullException.ThrowIfNull(exception);
        return new MethodReturn(null, exception, (object?[])_arguments.Clone());
    }

    public override string ToString()
        => $"{Method.DeclaringType?.Name}.{Method.Name}({string.Join(", ", _arguments.Select(static a => a ?? "null"))})";
}
