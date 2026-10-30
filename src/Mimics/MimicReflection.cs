using System.ComponentModel;
using System.Reflection;

namespace Mimics;

/// <summary>
/// Called by generated code to look up the interface methods it implements, once per mimic type.
/// </summary>
[EditorBrowsable(EditorBrowsableState.Never)]
public static class MimicReflection
{
    public static MethodInfo GetMethod(Type declaringType, string name, int genericParameterCount, Type[] parameterTypes)
    {
        ArgumentNullException.ThrowIfNull(declaringType);

        return declaringType.GetMethod(name, genericParameterCount, BindingFlags.Public | BindingFlags.Instance, null, parameterTypes, null)
            ?? throw new MimicException($"Could not find {declaringType.FullName}.{name}. The generated mimic is out of sync with the interface.");
    }
}
