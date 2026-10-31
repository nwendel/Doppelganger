namespace Simulacra;

/// <summary>
/// A link in the behavior pipeline of a simulacrum.
/// </summary>
public interface ISimulacrumBehavior
{
    /// <summary>
    /// Whether this behavior should run for the invocation. When it returns false the behavior is skipped.
    /// </summary>
    bool AppliesTo(IMethodInvocation invocation);

    /// <summary>
    /// Handles the invocation, either by returning a result or by calling <paramref name="next"/>.
    /// </summary>
    IMethodReturn Execute(IMethodInvocation invocation, ExecuteNext next);
}

/// <summary>
/// Runs the rest of the behavior pipeline.
/// </summary>
public delegate IMethodReturn ExecuteNext(IMethodInvocation invocation);
