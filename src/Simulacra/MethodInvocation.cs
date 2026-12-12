using System.Reflection;

namespace Simulacra;

/// <summary>
/// Default implementation of <see cref="IMethodInvocation"/>, created by generated simulacra.
/// </summary>
public sealed class MethodInvocation : IMethodInvocation
{
    private readonly object?[] _arguments;
    private readonly Func<ISimulacrum, object?[], object?>? _original;

    public MethodInvocation(ISimulacrum target, MethodInfo method, object?[] arguments)
        : this(target, method, arguments, null)
    {
    }

    /// <summary>
    /// Initializes a new instance of the <see cref="MethodInvocation"/> class for a call that can run the class's own
    /// implementation: <paramref name="original"/> gets the target and the arguments and returns the result.
    /// </summary>
    public MethodInvocation(ISimulacrum target, MethodInfo method, object?[] arguments, Func<ISimulacrum, object?[], object?>? original)
        : this(target, target, method, arguments, original)
    {
    }

    /// <summary>
    /// Initializes a new instance of the <see cref="MethodInvocation"/> class for a call made on
    /// <paramref name="instance"/>, which <paramref name="target"/> stands for in the pipeline: a method intercepted
    /// through an attribute, called on an instance of its class, or on none for a static method.
    /// </summary>
    public MethodInvocation(ISimulacrum target, object? instance, MethodInfo method, object?[] arguments, Func<ISimulacrum, object?[], object?>? original)
    {
        ArgumentNullException.ThrowIfNull(target);
        ArgumentNullException.ThrowIfNull(method);
        ArgumentNullException.ThrowIfNull(arguments);

        Target = target;
        Instance = instance;
        Method = method;
        _arguments = arguments;
        _original = original;
    }

    public ISimulacrum Target { get; }

    public object? Instance { get; }

    public MethodInfo Method { get; }

    public IReadOnlyList<object?> Arguments => _arguments;

    public bool CanCallOriginal => _original is not null;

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

    public IMethodReturn CallOriginal()
    {
        if (_original is null)
        {
            throw new NotSupportedException($"{Method.DeclaringType?.Name}.{Method.Name} has no original implementation to call.");
        }

        var arguments = (object?[])_arguments.Clone();
        try
        {
            return new MethodReturn(_original(Target, arguments), null, arguments);
        }
        catch (TargetInvocationException exception) when (exception.InnerException is not null)
        {
            return new MethodReturn(null, exception.InnerException, arguments);
        }
#pragma warning disable CA1031 // The original's exception is the call's result, as for any other behavior
        catch (Exception exception)
#pragma warning restore CA1031
        {
            return new MethodReturn(null, exception, arguments);
        }
    }

    public override string ToString()
        => $"{Method.DeclaringType?.Name}.{Method.Name}({string.Join(", ", _arguments.Select(static a => a ?? "null"))})";
}
