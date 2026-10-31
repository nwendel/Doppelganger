namespace Simulacra;

/// <summary>
/// Implemented by every generated simulacrum. Gives access to the behaviors that handle its invocations.
/// </summary>
public interface ISimulacrum
{
    /// <summary>
    /// The behaviors that handle invocations, in the order they run.
    /// </summary>
    IList<ISimulacrumBehavior> Behaviors { get; }
}
