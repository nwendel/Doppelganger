using System.ComponentModel;

namespace Doppelganger;

/// <summary>
/// Implemented by the members of a generated static class mock, which its <c>Setup</c> and <c>Verify</c> lambdas
/// receive. Lets the analyzer recognize them.
/// </summary>
[EditorBrowsable(EditorBrowsableState.Never)]
public interface IStaticClassMembers : IFluentInterface
{
}
