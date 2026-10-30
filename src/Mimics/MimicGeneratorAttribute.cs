namespace Mimics;

/// <summary>
/// Marks a generic factory method. The source generator emits a mimic for every set of interfaces
/// the method is called with, using its type arguments.
/// </summary>
[AttributeUsage(AttributeTargets.Method)]
public sealed class MimicGeneratorAttribute : Attribute
{
}
