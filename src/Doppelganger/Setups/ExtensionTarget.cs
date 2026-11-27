using Simulacra;

namespace Doppelganger.Setups;

/// <summary>
/// Stands for a mock in the invocations of an extension method called on its instance, which Doppelganger.Isolation
/// intercepts. The invocation's method is the static extension method, and its first argument the mock's instance: the
/// receiver, which matchers, callbacks and messages leave out, as the extension's caller writes it before the dot.
/// </summary>
internal sealed class ExtensionTarget(MockCore core) : ISimulacrum
{
    public IList<ISimulacrumBehavior> Behaviors { get; } = [core];

    /// <summary>
    /// Whether <paramref name="invocation"/> is an extension method called on a mock's instance.
    /// </summary>
    public static bool IsExtensionCall(IMethodInvocation invocation) => invocation.Target is ExtensionTarget;
}
