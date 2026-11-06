using System.Collections.Immutable;
using Microsoft.CodeAnalysis;

namespace SourceGeneration;

/// <summary>
/// Which members of a class a proxy of it handles, and how. The one place that decides it, shared by the Simulacra
/// generator, which overrides or hooks them, and the Doppelganger generator, which gives the mockable ones setup members.
/// A proxy derives from the class and overrides what it can; with the isolation package, a profiler hooks the rest.
/// </summary>
internal static class ClassMembers
{
    /// <summary>
    /// The members of <paramref name="class"/> and its base classes that a proxy generated in <paramref name="within"/>
    /// handles, most derived first, with how each is handled. <paramref name="isolated"/> is whether the isolation
    /// package is referenced. An abstract member whose signature a proxy can't handle, such as a ref return, is still
    /// returned, for the caller to report.
    /// </summary>
    public static IEnumerable<(ISymbol Member, ClassMemberKind Kind)> Get(INamedTypeSymbol @class, IAssemblySymbol within, bool isolated)
    {
        var seen = new HashSet<string>(StringComparer.Ordinal);
        for (var type = @class; type is { SpecialType: not SpecialType.System_Object }; type = type.BaseType)
        {
            foreach (var member in type.GetMembers())
            {
                // Every member hides the ones of base classes with its signature, overridable or not
                if (member is IMethodSymbol { MethodKind: not MethodKind.Ordinary } || member.IsImplicitlyDeclared || GetSignature(member) is not { } signature || !seen.Add(signature))
                {
                    continue;
                }

                if (GetKind(member, @class, within, isolated) is { } kind)
                {
                    yield return (member, kind);
                }
            }
        }
    }

    /// <summary>
    /// The accessor a proxy overrides or hooks for a property it handles, or null: an override may override only some of
    /// the accessors, so each is looked up along the overridden properties. Accessors that aren't mockable keep their
    /// implementation, unless they are abstract.
    /// </summary>
    public static IMethodSymbol? GetAccessor(IPropertySymbol property, bool getter, IAssemblySymbol within)
    {
        for (var current = property; current is not null; current = current.OverriddenProperty)
        {
            if ((getter ? current.GetMethod : current.SetMethod) is { } accessor)
            {
                return (accessor.IsAbstract && Constructors.IsAccessibleToDerived(accessor, within)) || IsMockable(accessor, within)
                    ? accessor
                    : null;
            }
        }

        return null;
    }

    /// <summary>
    /// Whether test code in <paramref name="within"/> can call the member, so it can be set up: public members, and
    /// internal ones of the same assembly or one that grants it [InternalsVisibleTo]. Protected and private members
    /// can't be.
    /// </summary>
    public static bool IsMockable(ISymbol member, IAssemblySymbol within) => member.DeclaredAccessibility switch
    {
        Accessibility.Public => true,
        Accessibility.Internal or Accessibility.ProtectedOrInternal => SymbolEqualityComparer.Default.Equals(member.ContainingAssembly, within) || member.ContainingAssembly.GivesAccessTo(within),
        _ => false,
    };

    /// <summary>
    /// Mockable: callable by the test (<see cref="IsMockable(ISymbol, IAssemblySymbol)"/>), and virtual, abstract or a
    /// non-sealed override of a class that can be derived from. With the isolation package, also hooked: callable,
    /// non-virtual or sealed instance members, and every member of a sealed class, when the profiler can hook them.
    /// Everything else keeps its implementation: static members, members that aren't callable, and the members of
    /// <see cref="object"/>, so Equals, GetHashCode and ToString keep working on the proxy. Abstract members have no
    /// implementation to keep, so the proxy must override those whatever their accessibility.
    /// </summary>
    private static ClassMemberKind? GetKind(ISymbol member, INamedTypeSymbol @class, IAssemblySymbol within, bool isolated)
    {
        if (member.IsStatic || OverridesObject(member))
        {
            return null;
        }

        var overridable = !@class.IsSealed && !member.IsSealed && (member.IsVirtual || member.IsAbstract || member.IsOverride);
        if (!overridable)
        {
            return isolated && IsMockable(member, within) && IsHookable(member) ? ClassMemberKind.Hooked : null;
        }

        // A virtual member with a signature a proxy can't handle keeps its implementation; an abstract one is the
        // caller's to report
        if (!member.IsAbstract && !Signatures.IsSupported(member))
        {
            return null;
        }

        if (!Constructors.IsAccessibleToDerived(member, within))
        {
            return member.IsAbstract ? ClassMemberKind.Inaccessible : null;
        }

        return IsMockable(member, within) ? ClassMemberKind.Mockable
            : member.IsAbstract ? ClassMemberKind.Required
            : null;
    }

    // The profiler's prologue boxes the arguments and hands over the instance: generic methods and members of generic
    // types (whose type arguments it doesn't know), by-reference parameters (which need writing back) and anything a
    // proxy can't box are left alone
    private static bool IsHookable(ISymbol member)
    {
        if (!Signatures.IsSupported(member) || IsGeneric(member.ContainingType))
        {
            return false;
        }

        return member switch
        {
            IMethodSymbol method => !method.IsGenericMethod && !method.IsAbstract && method.Parameters.All(static p => p.RefKind == RefKind.None),
            IPropertySymbol property => !property.IsAbstract && property.Parameters.All(static p => p.RefKind == RefKind.None),
            IEventSymbol @event => !@event.IsAbstract,
            _ => false,
        };
    }

    private static bool IsGeneric(INamedTypeSymbol? type)
    {
        for (; type is not null; type = type.ContainingType)
        {
            if (type.IsGenericType)
            {
                return true;
            }
        }

        return false;
    }

    private static bool OverridesObject(ISymbol member)
    {
        var method = member as IMethodSymbol;
        while (method?.OverriddenMethod is { } overridden)
        {
            method = overridden;
        }

        return method?.ContainingType.SpecialType == SpecialType.System_Object;
    }

    /// <summary>
    /// What a member of a derived class with the same signature hides or overrides. Method type parameters count by
    /// position, as an override may rename them.
    /// </summary>
    private static string? GetSignature(ISymbol member)
    {
        static string Parameters(ImmutableArray<IParameterSymbol> parameters)
            => string.Join(",", parameters.Select(static p => (p.RefKind == RefKind.None ? string.Empty : "&") + (p.Type is ITypeParameterSymbol { TypeParameterKind: TypeParameterKind.Method } t ? "!!" + t.Ordinal : p.Type.ToDisplayString(SymbolDisplayFormat.FullyQualifiedFormat))));

        return member switch
        {
            IMethodSymbol method => $"M:{method.Name}`{method.Arity}({Parameters(method.Parameters)})",
            IPropertySymbol { IsIndexer: true } indexer => $"P:[{Parameters(indexer.Parameters)}]",
            IPropertySymbol property => $"P:{property.Name}",
            IEventSymbol @event => $"E:{@event.Name}",
            _ => null,
        };
    }
}

/// <summary>
/// How a proxy of a class handles one of its members, from <see cref="ClassMembers.Get"/>.
/// </summary>
internal enum ClassMemberKind
{
    /// <summary>Overridden, and set up and verified through the mock.</summary>
    Mockable,

    /// <summary>Abstract and not callable by the test: overridden, as it must be, but not mockable.</summary>
    Required,

    /// <summary>Abstract and not accessible from the proxy's assembly, so no proxy can derive from the class.</summary>
    Inaccessible,

    /// <summary>Can't be overridden, so hooked by the isolation profiler, and set up and verified through the mock.</summary>
    Hooked,
}
