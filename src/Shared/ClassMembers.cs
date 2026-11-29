using System.Collections.Immutable;
using Microsoft.CodeAnalysis;

namespace SourceGeneration;

// The one place that decides which class members a proxy overrides (or, with isolation, hooks). Shared by both
// generators.
internal static class ClassMembers
{
    // Most derived first. Abstract members a proxy can't handle (e.g. ref returns) are still returned, for the caller
    // to report.
    public static IEnumerable<(ISymbol Member, ClassMemberKind Kind)> Get(INamedTypeSymbol @class, IAssemblySymbol within, bool isolated)
    {
        var seen = new HashSet<string>(StringComparer.Ordinal);
        for (var type = @class; type is { SpecialType: not SpecialType.System_Object }; type = type.BaseType)
        {
            foreach (var member in type.GetMembers())
            {
                // A member hides base members with the same signature, overridable or not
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

    // An override may only override some accessors, so each is looked up along the overridden properties. Non-mockable
    // accessors keep their implementation unless abstract.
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

    // Public, or internal and visible to within. Protected and private can't be called from a test.
    public static bool IsMockable(ISymbol member, IAssemblySymbol within) => member.DeclaredAccessibility switch
    {
        Accessibility.Public => true,
        Accessibility.Internal or Accessibility.ProtectedOrInternal => SymbolEqualityComparer.Default.Equals(member.ContainingAssembly, within) || member.ContainingAssembly.GivesAccessTo(within),
        _ => false,
    };

    // Mockable: callable by the test, and virtual, abstract or a non-sealed override. With isolation, also callable
    // non-virtual or sealed members, and everything in a sealed class, if the profiler can hook them.
    // Statics, uncallable members and object's members (Equals, GetHashCode, ToString) keep their implementation.
    // Abstract members have none to keep, so they're always overridden.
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

        // Virtual: keep the implementation. Abstract: the caller reports it.
        if (!member.IsAbstract && !Signatures.IsSupported(member))
        {
            return null;
        }

        if (!Constructors.IsAccessibleToDerived(member, within))
        {
            return member.IsAbstract ? ClassMemberKind.Inaccessible : null;
        }

        return IsMockable(member, within)
            ? ClassMemberKind.Mockable
            : member.IsAbstract ? ClassMemberKind.Required : null;
    }

    // The prologue boxes arguments and passes the instance, so skip anything unboxable, and members of generic classes
    // (all instantiations share one method token). A generic method passes its type arguments too. A method's by-ref
    // arguments are assigned after the call; an indexer's have no setup member.
    private static bool IsHookable(ISymbol member)
    {
        if (!Signatures.IsSupported(member) || IsGeneric(member.ContainingType))
        {
            return false;
        }

        return member switch
        {
            IMethodSymbol method => !method.IsAbstract,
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

    // Method type parameters count by position, since an override may rename them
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

internal enum ClassMemberKind
{
    // Overridden and mockable
    Mockable,

    // Abstract but not callable by the test: overridden, not mockable
    Required,

    // Abstract and inaccessible from the proxy's assembly: the class can't be derived from
    Inaccessible,

    // Can't be overridden: hooked by the profiler instead
    Hooked,
}
