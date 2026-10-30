namespace Mimics;

/// <summary>
/// Implemented by every generated mimic. Gives access to the behaviors that handle its invocations.
/// </summary>
public interface IMimic
{
    /// <summary>
    /// The behaviors that handle invocations, in the order they run.
    /// </summary>
    IList<IMimicBehavior> Behaviors { get; }
}
