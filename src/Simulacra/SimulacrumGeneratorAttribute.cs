namespace Simulacra;

/// <summary>
/// Marks a generic factory method. The source generator emits a simulacrum for every set of interfaces
/// the method is called with, using its type arguments.
/// </summary>
[AttributeUsage(AttributeTargets.Method)]
public sealed class SimulacrumGeneratorAttribute : Attribute
{
}
