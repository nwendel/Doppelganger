namespace Simulacra.Behaviors;

/// <summary>
/// Records every invocation and its result, then passes it on.
/// </summary>
public sealed class RecordingBehavior : ISimulacrumBehavior
{
    private readonly List<(IMethodInvocation Invocation, IMethodReturn Return)> _invocations = [];

    public IReadOnlyList<(IMethodInvocation Invocation, IMethodReturn Return)> Invocations => _invocations;

    public bool AppliesTo(IMethodInvocation invocation) => true;

    public IMethodReturn Execute(IMethodInvocation invocation, ExecuteNext next)
    {
        ArgumentNullException.ThrowIfNull(next);

        var result = next(invocation);
        _invocations.Add((invocation, result));
        return result;
    }
}
