namespace Simulacra;

/// <summary>
/// Marks what makes the source generator generate. On a generic factory method, or a constructor of a generic type: a
/// simulacrum for every set of interfaces, delegate type or class the method is called with, or the type is created
/// with, using its type arguments. On an attribute class that implements <see cref="ISimulacrumBehavior"/>: the
/// interception of every method that carries the attribute, through the isolation package. From startup, each call of
/// such a method runs through the method's own instance of the attribute, then any other such attributes on it in the
/// order they are written, then the method itself, which <see cref="IMethodInvocation.CallOriginal"/> runs.
/// </summary>
[AttributeUsage(AttributeTargets.Method | AttributeTargets.Constructor | AttributeTargets.Class)]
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
