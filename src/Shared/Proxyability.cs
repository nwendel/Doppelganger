using Microsoft.CodeAnalysis;

namespace SourceGeneration;

/// <summary>
/// Which types can be proxied: a set of interfaces, a single delegate type, or a single class that can be derived from.
/// Whether the class has a constructor to call is <see cref="Constructors"/>'s to say. Shared by the Simulacra generator, which
/// reports the types it can't simulate, and the Doppelganger generator, which generates setup members only for the
/// types it can mock.
/// </summary>
internal static class Proxyability
{
    /// <summary>
    /// Whether <paramref name="types"/> can be proxied together. <see cref="ProxyCheck.Deferred"/> means a type
    /// parameter is among them, as in a generic factory, whose own callers are checked instead.
    /// </summary>
    public static ProxyCheck Check(IReadOnlyList<ITypeSymbol> types, out string? reason)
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
                INamedTypeSymbol { TypeKind: TypeKind.Class, IsSealed: true } => "it is a sealed class",
                INamedTypeSymbol { TypeKind: TypeKind.Class } => null,
                INamedTypeSymbol { TypeKind: TypeKind.Struct } => "it is a struct",
                INamedTypeSymbol { TypeKind: TypeKind.Enum } => "it is an enum",
                IArrayTypeSymbol => "it is an array",
                _ => "it is not an interface, a delegate type or a class",
            };

            if (reason is not null)
            {
                reason = $"'{type.ToDisplayString()}' cannot be proxied because {reason}; only interfaces, delegate types and classes that can be derived from can";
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
