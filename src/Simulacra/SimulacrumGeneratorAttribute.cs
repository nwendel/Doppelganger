namespace Simulacra;

/// <summary>
/// Marks a generic factory method, or a constructor of a generic type. The source generator emits a simulacrum for every
/// set of interfaces, delegate type or class the method is called with, or the type is created with, using its type
/// arguments.
/// </summary>
[AttributeUsage(AttributeTargets.Method | AttributeTargets.Constructor)]
public sealed class SimulacrumGeneratorAttribute : Attribute
{
    /// <summary>
    /// Whether the method passes one of the class's constructors and its arguments on to the simulacrum, as
    /// <see cref="Simulacrum.Create{T}(SimulacrumConstructor, IEnumerable{ISimulacrumBehavior})"/> does. Only such
    /// methods create classes; calling any other with a class is a compile error, so creating a class always names a
    /// constructor, its parameterless one included.
    /// </summary>
    public bool ConstructorArguments { get; set; }
}
