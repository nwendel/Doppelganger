using Simulacra;

namespace Doppelganger.Setups;

// Stands in for the mock as the target of an intercepted extension call. The method is the static extension method and
// the first argument the receiver, which matchers, callbacks and messages leave out.
internal sealed class ExtensionTarget(MockCore core) : ISimulacrum
{
    public IList<ISimulacrumBehavior> Behaviors { get; } = [core];

    public static bool IsExtensionCall(IMethodInvocation invocation) => invocation.Target is ExtensionTarget;
}
