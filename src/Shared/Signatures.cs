using Microsoft.CodeAnalysis;

namespace SourceGeneration;

/// <summary>
/// Which signatures a proxy can handle: arguments and results pass through the pipeline boxed, so ref returns, ref
/// structs and pointers can't. Shared by the Simulacra generator, which reports or skips such members, and the
/// Doppelganger generator, which gives them no setup member.
/// </summary>
internal static class Signatures
{
    public static bool IsSupported(ITypeSymbol returnType, bool returnsByRef, IEnumerable<IParameterSymbol> parameters)
        => !returnsByRef && IsSupported(returnType) && parameters.All(static p => IsSupported(p.Type));

    public static bool IsSupported(ITypeSymbol type)
        => !type.IsRefLikeType && type.TypeKind is not (TypeKind.Pointer or TypeKind.FunctionPointer);

    /// <summary>
    /// Whether a method, property or indexer has a signature a proxy can handle; events always do.
    /// </summary>
    public static bool IsSupported(ISymbol member) => member switch
    {
        IMethodSymbol method => IsSupported(method.ReturnType, method.ReturnsByRef || method.ReturnsByRefReadonly, method.Parameters),
        IPropertySymbol property => IsSupported(property.Type, property.ReturnsByRef || property.ReturnsByRefReadonly, property.Parameters),
        _ => true,
    };
}
