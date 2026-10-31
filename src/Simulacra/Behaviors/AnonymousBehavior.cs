namespace Simulacra.Behaviors;

/// <summary>
/// A behavior built from delegates.
/// </summary>
public sealed class AnonymousBehavior(
    Func<IMethodInvocation, ExecuteNext, IMethodReturn> execute,
    Func<IMethodInvocation, bool>? appliesTo = null)
    : ISimulacrumBehavior
{
    public bool AppliesTo(IMethodInvocation invocation) => appliesTo?.Invoke(invocation) ?? true;

    public IMethodReturn Execute(IMethodInvocation invocation, ExecuteNext next) => execute(invocation, next);
}
