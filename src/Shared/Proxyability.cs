using Microsoft.CodeAnalysis;

namespace SourceGeneration;

// Interfaces, one delegate, or one derivable class (or sealed, with isolation). Shared by both generators.
internal static class Proxyability
{
    // Deferred means a type parameter is involved, as in a generic factory; its callers get checked instead
    public static ProxyCheck Check(IReadOnlyList<ITypeSymbol> types, out string? reason, bool isolated = false, string? hint = null)
    {
        reason = null;
        if (types.Any(ContainsTypeParameter))
        {
            return ProxyCheck.Deferred;
        }

        foreach (var type in types)
        {
            reason = type switch
            {
                INamedTypeSymbol { TypeKind: TypeKind.Interface or TypeKind.Delegate } => null,
                INamedTypeSymbol { TypeKind: TypeKind.Class, IsStatic: true } => "it is a static class",
                INamedTypeSymbol { TypeKind: TypeKind.Class, IsRecord: true } => "it is a record, which only records can derive from",
                INamedTypeSymbol { TypeKind: TypeKind.Class, IsSealed: true } when !isolated => $"it is a sealed class, which only the isolation profiler can hook: {hint ?? "reference Simulacra.Isolation"} to mock sealed classes",
                INamedTypeSymbol { TypeKind: TypeKind.Class, IsSealed: true, ContainingAssembly: { } assembly } when assembly.GetTypeByMetadataName("System.Object") is not null => "it is a sealed class of the core library, which the isolation profiler doesn't hook",
                INamedTypeSymbol { TypeKind: TypeKind.Class } => null,
                INamedTypeSymbol { TypeKind: TypeKind.Struct } => "it is a struct",
                INamedTypeSymbol { TypeKind: TypeKind.Enum } => "it is an enum",
                IArrayTypeSymbol => "it is an array",
                _ => "it is not an interface, a delegate type or a class",
            };

            if (reason is not null)
            {
                reason = $"'{type.ToDisplayString()}' cannot be proxied because {reason}";
                return ProxyCheck.Unsupported;
            }
        }

        if (types.Count > 1 && types.Any(static t => t.TypeKind == TypeKind.Delegate))
        {
            reason = "a delegate type is proxied on its own, not together with other types";
            return ProxyCheck.Unsupported;
        }

        if (types.Count > 1 && types.Any(static t => t.TypeKind == TypeKind.Class))
        {
            reason = "a class is proxied on its own, not together with other types";
            return ProxyCheck.Unsupported;
        }

        return ProxyCheck.Supported;
    }

    private static bool ContainsTypeParameter(ITypeSymbol type) => type switch
    {
        ITypeParameterSymbol => true,
        IArrayTypeSymbol array => ContainsTypeParameter(array.ElementType),
        INamedTypeSymbol named => named.TypeArguments.Any(ContainsTypeParameter) || (named.ContainingType is { } containing && ContainsTypeParameter(containing)),
        _ => false,
    };
}
