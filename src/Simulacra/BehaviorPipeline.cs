namespace Simulacra;

/// <summary>
/// Runs an invocation through a list of behaviors, chain of responsibility style.
/// </summary>
public sealed class BehaviorPipeline
{
    public BehaviorPipeline(IEnumerable<ISimulacrumBehavior> behaviors)
    {
        ArgumentNullException.ThrowIfNull(behaviors);
        Behaviors = [.. behaviors];
    }

    public IList<ISimulacrumBehavior> Behaviors { get; }

    /// <summary>
    /// Runs the invocation and returns its result. When no behavior handles it, the result carries a
    /// <see cref="NotImplementedException"/>.
    /// </summary>
    public IMethodReturn Invoke(IMethodInvocation invocation)
    {
        ArgumentNullException.ThrowIfNull(invocation);

        // Snapshot so behaviors may change the list for later calls without affecting this one
        var behaviors = Behaviors.ToArray();
        return Next(0)(invocation);

        ExecuteNext Next(int start) => current =>
        {
            for (var i = start; i < behaviors.Length; i++)
            {
                if (behaviors[i].AppliesTo(current))
                {
                    return behaviors[i].Execute(current, Next(i + 1));
                }
            }

            return current.CreateExceptionReturn(new NotImplementedException($"No behavior handled {current}"));
        };
    }

    /// <summary>
    /// Runs the invocation and throws if its result carries an exception.
    /// </summary>
    public IMethodReturn Execute(IMethodInvocation invocation)
        => Invoke(invocation).ThrowIfException();
}
