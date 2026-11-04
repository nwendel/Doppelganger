using System.Collections.Immutable;
using Microsoft.CodeAnalysis;

namespace SourceGeneration;

/// <summary>
/// Which members of a class a proxy deriving from it handles. The one place that decides it, shared by the Simulacra
/// generator, which overrides them, and the Doppelganger generator, which gives the mockable ones setup members.
/// </summary>
internal static class ClassMembers
{
    /// <summary>
    /// The members of <paramref name="class"/> and its base classes that a class derived from it in
    /// <paramref name="within"/> overrides, most derived first, with how each is handled. An abstract member whose
    /// signature a proxy can't handle, such as a ref return, is still returned, for the caller to report.
    /// </summary>
    public static IEnumerable<(ISymbol Member, ClassMemberKind Kind)> Get(INamedTypeSymbol @class, IAssemblySymbol within)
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

                if (GetKind(member, within) is { } kind)
                {
                    yield return (member, kind);
                }
            }
        }
    }

    /// <summary>
    /// The accessor a proxy overrides for a property it handles, or null: an override may override only some of the
    /// accessors, so each is looked up along the overridden properties. Accessors that aren't public keep their
    /// implementation, unless they are abstract; only public ones are mockable.
    /// </summary>
    public static IMethodSymbol? GetAccessor(IPropertySymbol property, bool getter, IAssemblySymbol within)
    {
        for (var current = property; current is not null; current = current.OverriddenProperty)
        {
            if ((getter ? current.GetMethod : current.SetMethod) is { } accessor)
            {
                return Constructors.IsAccessibleToDerived(accessor, within) && (accessor.IsAbstract || accessor.DeclaredAccessibility == Accessibility.Public)
                    ? accessor
                    : null;
            }
        }

        return null;
    }

    /// <summary>
    /// Mockable: public and virtual, abstract or a non-sealed override. Other members keep their implementation: non-virtual,
    /// sealed and static members, virtual members that aren't public, and the members of <see cref="object"/>, so
    /// Equals, GetHashCode and ToString keep working on the proxy. Abstract members have no implementation to keep, so
    /// the proxy must override those whatever their accessibility.
    /// </summary>
    private static ClassMemberKind? GetKind(ISymbol member, IAssemblySymbol within)
    {
        // A virtual member with a signature a proxy can't handle keeps its implementation; an abstract one is the
        // caller's to report
        if (member.IsStatic || member.IsSealed || !(member.IsVirtual || member.IsAbstract || member.IsOverride) || OverridesObject(member)
            || (!member.IsAbstract && !Signatures.IsSupported(member)))
        {
            return null;
        }

        if (!Constructors.IsAccessibleToDerived(member, within))
        {
            return member.IsAbstract ? ClassMemberKind.Inaccessible : null;
        }

        return member.DeclaredAccessibility == Accessibility.Public ? ClassMemberKind.Mockable
            : member.IsAbstract ? ClassMemberKind.Required
            : null;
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

    /// <summary>Abstract and not public: overridden, as it must be, but not mockable.</summary>
    Required,

    /// <summary>Abstract and not accessible from the proxy's assembly, so no proxy can derive from the class.</summary>
    Inaccessible,
}
