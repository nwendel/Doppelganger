namespace Simulacra;

/// <summary>
/// The result of an invocation on a simulacrum.
/// </summary>
public interface IMethodReturn
{
    /// <summary>
    /// The value returned to the caller, or null for void methods.
    /// </summary>
    object? ReturnValue { get; }

    /// <summary>
    /// The exception thrown to the caller, if any.
    /// </summary>
    Exception? Exception { get; }

    /// <summary>
    /// The final argument values, in parameter order. <c>ref</c> and <c>out</c> parameters are assigned from these.
    /// </summary>
    IReadOnlyList<object?> Arguments { get; }
}
