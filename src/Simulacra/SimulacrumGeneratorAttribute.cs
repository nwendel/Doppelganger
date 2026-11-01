namespace Simulacra;

/// <summary>
/// Marks a generic factory method, or a constructor of a generic type. The source generator emits a simulacrum for every
/// set of interfaces the method is called with, or the type is created with, using its type arguments.
/// </summary>
[AttributeUsage(AttributeTargets.Method | AttributeTargets.Constructor)]
public sealed class SimulacrumGeneratorAttribute : Attribute
{
}
