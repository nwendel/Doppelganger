namespace Simulacra.Isolation;

/// <summary>
/// When an interception handles a call.
/// </summary>
public sealed class InterceptionOptions
{
    /// <summary>
    /// Checked on every call of the method: the handler runs while it returns true, and the real method otherwise. Null,
    /// the default, handles every call.
    /// </summary>
    public Func<bool>? IsActive { get; init; }

    /// <summary>
    /// Whether only calls made from marked code are handled: the assemblies an entry assembly names as
    /// <c>[AssemblyMetadata("Simulacra.Isolation.MarkedCode", name)]</c>. Calls from anywhere else, such as .NET or
    /// packages, run the real method. Calls from marked code are told apart by markers the profiler puts in front of them,
    /// which <see cref="Interception.MarkCalls"/> must have placed before that code first runs.
    /// </summary>
    public bool MarkedCallsOnly { get; init; }

    /// <summary>
    /// With <see cref="MarkedCallsOnly"/>, called for each call from observed code that the handler would otherwise have
    /// handled: the assemblies named as <c>[AssemblyMetadata("Simulacra.Isolation.ObservedCode", name)]</c>. It's given
    /// the instance, or for <see cref="Interception.InterceptFirstArgument"/> the first argument. True handles the call as
    /// if it came from marked code; false runs the real method.
    /// </summary>
    public Func<object?, bool>? ObservedCall { get; init; }
}
