namespace Doppelganger;

/// <summary>
/// A setup that is complete. Only a complete setup can be returned from the lambda passed to <see cref="Mock{T}.Setup"/>,
/// so a member that returns a value without <c>Returns</c> or <c>Throws</c> does not compile.
/// </summary>
public interface ICompletedSetup : IFluentInterface
{
}
