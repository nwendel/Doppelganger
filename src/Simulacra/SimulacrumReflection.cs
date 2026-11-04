using System.ComponentModel;
using System.Reflection;

namespace Simulacra;

/// <summary>
/// Called by generated code to look up the interface methods it implements, or the class methods it overrides, once per
/// simulacrum type.
/// </summary>
[EditorBrowsable(EditorBrowsableState.Never)]
public static class SimulacrumReflection
{
    public static MethodInfo GetMethod(Type declaringType, string name, int genericParameterCount, Type[] parameterTypes)
    {
        ArgumentNullException.ThrowIfNull(declaringType);

        return declaringType.GetMethod(name, genericParameterCount, BindingFlags.Public | BindingFlags.Instance, null, parameterTypes, null)
            ?? throw new SimulacrumException($"Could not find {declaringType.FullName}.{name}. The generated simulacrum is out of sync with the interface.");
    }

    /// <summary>
    /// Looks up a method of a class that a simulacrum overrides, on the class that declares it, so protected members
    /// are found too.
    /// </summary>
    public static MethodInfo GetDeclaredMethod(Type declaringType, string name, int genericParameterCount, Type[] parameterTypes)
    {
        ArgumentNullException.ThrowIfNull(declaringType);

        return declaringType.GetMethod(name, genericParameterCount, BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance | BindingFlags.DeclaredOnly, null, parameterTypes, null)
            ?? throw new SimulacrumException($"Could not find {declaringType.FullName}.{name}. The generated simulacrum is out of sync with the class.");
    }
}
