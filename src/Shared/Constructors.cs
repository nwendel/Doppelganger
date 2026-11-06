using System.Collections.Immutable;
using Microsoft.CodeAnalysis;

namespace SourceGeneration;

/// <summary>
/// The constructors of a class that its simulacrum can call. Shared by the Simulacra generator, which gives the
/// simulacrum one constructor for each, and the Doppelganger generator, which gives the mock a <c>New</c> member for each,
/// so both see the same set.
/// </summary>
internal static class Constructors
{
    /// <summary>
    /// The constructors of <paramref name="type"/> that a class derived from it in <paramref name="within"/> can call,
    /// with arguments that can be passed boxed. A sealed class, which the isolation profiler hooks, is created as itself,
    /// so its constructors must be callable from <paramref name="within"/>.
    /// </summary>
    public static ImmutableArray<IMethodSymbol> GetCallable(INamedTypeSymbol type, IAssemblySymbol within)
        => [.. type.InstanceConstructors.Where(c => (type.IsSealed ? ClassMembers.IsMockable(c, within) : IsAccessibleToDerived(c, within)) && c.Parameters.All(IsSupported))];

    /// <summary>
    /// Whether a class derived from the member's class in <paramref name="within"/> can use or override it: public and
    /// protected members always, internal and private protected ones only in their own assembly, or one it grants
    /// [InternalsVisibleTo].
    /// </summary>
    public static bool IsAccessibleToDerived(ISymbol member, IAssemblySymbol within) => member.DeclaredAccessibility switch
    {
        Accessibility.Public or Accessibility.Protected or Accessibility.ProtectedOrInternal => true,
        Accessibility.Internal or Accessibility.ProtectedAndInternal => SymbolEqualityComparer.Default.Equals(member.ContainingAssembly, within) || member.ContainingAssembly.GivesAccessTo(within),
        _ => false,
    };

    /// <summary>
    /// The documentation comment ID that names a constructor at runtime, such as <c>M:Shop.Repository.#ctor(System.String)</c>.
    /// </summary>
    public static string GetId(IMethodSymbol constructor) => constructor.GetDocumentationCommentId() ?? constructor.ToDisplayString();

    // By-reference arguments can't be handed back through the boxed arguments, and ref structs can't be boxed
    private static bool IsSupported(IParameterSymbol parameter)
        => parameter.RefKind is RefKind.None or RefKind.In or RefKind.RefReadOnlyParameter && Signatures.IsSupported(parameter.Type);
}
