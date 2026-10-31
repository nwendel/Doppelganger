namespace Simulacra;

internal sealed class MethodReturn(object? returnValue, Exception? exception, object?[] arguments) : IMethodReturn
{
    public object? ReturnValue { get; } = returnValue;

    public Exception? Exception { get; } = exception;

    public IReadOnlyList<object?> Arguments { get; } = arguments;
}
