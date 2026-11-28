using Microsoft.CodeAnalysis;

namespace SourceGeneration;

// Arguments and results are boxed through the pipeline, so ref returns, ref structs and pointers are out. Shared by
// both generators.
internal static class Signatures
{
    public static bool IsSupported(ITypeSymbol returnType, bool returnsByRef, IEnumerable<IParameterSymbol> parameters)
        => !returnsByRef && IsSupported(returnType) && parameters.All(static p => IsSupported(p.Type));

    public static bool IsSupported(ITypeSymbol type)
        => !type.IsRefLikeType && type.TypeKind is not (TypeKind.Pointer or TypeKind.FunctionPointer);

    public static bool IsSupported(ISymbol member) => member switch
    {
        IMethodSymbol method => IsSupported(method.ReturnType, method.ReturnsByRef || method.ReturnsByRefReadonly, method.Parameters),
        IPropertySymbol property => IsSupported(property.Type, property.ReturnsByRef || property.ReturnsByRefReadonly, property.Parameters),
        _ => true,
    };
}
