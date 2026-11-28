using System.Collections.Immutable;
using Microsoft.CodeAnalysis;

namespace SourceGeneration;

// Shared by both generators so the simulacrum's constructors and the mock's New members line up
internal static class Constructors
{
    // Sealed classes are hooked by the profiler and created as themselves, so their constructors must be callable from
    // within
    public static ImmutableArray<IMethodSymbol> GetCallable(INamedTypeSymbol type, IAssemblySymbol within)
        => [.. type.InstanceConstructors.Where(c => (type.IsSealed ? ClassMembers.IsMockable(c, within) : IsAccessibleToDerived(c, within)) && c.Parameters.All(IsSupported))];

    // internal and private protected only within the same assembly or one it grants [InternalsVisibleTo]
    public static bool IsAccessibleToDerived(ISymbol member, IAssemblySymbol within) => member.DeclaredAccessibility switch
    {
        Accessibility.Public or Accessibility.Protected or Accessibility.ProtectedOrInternal => true,
        Accessibility.Internal or Accessibility.ProtectedAndInternal => SymbolEqualityComparer.Default.Equals(member.ContainingAssembly, within) || member.ContainingAssembly.GivesAccessTo(within),
        _ => false,
    };

    // E.g. M:Shop.Repository.#ctor(System.String)
    public static string GetId(IMethodSymbol constructor) => constructor.GetDocumentationCommentId() ?? constructor.ToDisplayString();

    // By-ref arguments can't come back through boxed arguments, and ref structs can't be boxed
    private static bool IsSupported(IParameterSymbol parameter)
        => parameter.RefKind is RefKind.None or RefKind.In or RefKind.RefReadOnlyParameter && Signatures.IsSupported(parameter.Type);
}
