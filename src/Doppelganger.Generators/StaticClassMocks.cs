using System.Collections.Immutable;
using System.Runtime.CompilerServices;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace Doppelganger.Generators;

// Mock classes such as System.IO.FileStaticMock for File, in the class's own namespace, for every accessible top-level,
// non-generic static class of a referenced assembly that has statics of its own (not just extension methods). The test
// project's own static classes get none.
// Static classes can't be type arguments, so StaticMock<T> doesn't work for them. The class is generated up front as a
// shell; setup members only once the project names it.
internal static class StaticClassMocks
{
    public const string Suffix = "StaticMock";

    // Lives in Doppelganger.Isolation
    private const string _baseTypeName = "Doppelganger.StaticClassMock`1";

    private const int _editorBrowsableNever = 1;

    // Only for assemblies that don't grant internals to this compilation, so the result doesn't depend on it. Metadata
    // symbols are reused while references don't change, so each assembly is read once.
    private static readonly ConditionalWeakTable<IAssemblySymbol, AssemblyIndex> _cache = new();

    // Only with Doppelganger.Isolation, which has the base class
    public static bool IsEnabled(Compilation compilation) => compilation.GetTypeByMetadataName(_baseTypeName) is not null;

    // Ordered by full name. Classes declared twice (two assemblies, or an assembly and the project) are left out, as
    // are ones whose mock class name is taken.
    public static EquatableArray<StaticClassInfo> GetReferenced(Compilation compilation, CancellationToken cancellationToken)
    {
        if (!IsEnabled(compilation))
        {
            return default;
        }

        var classes = new Dictionary<string, StaticClassInfo?>(StringComparer.Ordinal);
        var taken = new HashSet<string>(StringComparer.Ordinal);
        foreach (var assembly in GetReferencedAssemblies(compilation))
        {
            cancellationToken.ThrowIfCancellationRequested();
            var index = GetIndex(assembly, compilation);
            foreach (var info in index.Classes)
            {
                // Ambiguous when two assemblies declare it
                classes[info.FullName] = classes.ContainsKey(info.FullName) ? null : info;
            }

            taken.UnionWith(index.MockNames);
        }

        var source = compilation.Assembly;
        var sourceNames = source.TypeNames;
        var referenced = classes.Values
            .Where(info => info is not null
                && !taken.Contains(info.FullMockName)
                && !(sourceNames.Contains(info.Name) && source.GetTypeByMetadataName(info.FullName) is not null)
                && !(sourceNames.Contains(info.MockName) && source.GetTypeByMetadataName(info.FullMockName) is not null))
            .Select(static info => info!)
            .OrderBy(static info => info.FullMockName, StringComparer.Ordinal);
        return new([.. referenced]);
    }

    // Mock classes aren't in the compilation the generator sees, so the name doesn't bind; if it does, it's something
    // else
    public static INamedTypeSymbol? Resolve(SemanticModel model, IdentifierNameSyntax identifier, CancellationToken cancellationToken)
    {
        var info = model.GetSymbolInfo(identifier, cancellationToken);
        if (info.Symbol is not null || !info.CandidateSymbols.IsEmpty || !IsEnabled(model.Compilation))
        {
            return null;
        }

        var name = Strip(identifier.Identifier.ValueText);
        if (name is null)
        {
            return null;
        }

        // System.IO.FileStaticMock: namespace on the left
        ExpressionSyntax? left = identifier.Parent switch
        {
            QualifiedNameSyntax qualified when qualified.Right == identifier => qualified.Left,
            MemberAccessExpressionSyntax access when access.Name == identifier => access.Expression,
            _ => null,
        };

        if (left is not null)
        {
            return model.GetSymbolInfo(left, cancellationToken).Symbol is INamespaceSymbol @namespace ? Find(@namespace, name, model.Compilation) : null;
        }

        return Lookup(model, identifier.SpanStart, name);
    }

    // The class of that name in scope, or else the one eligible class with that name
    public static INamedTypeSymbol? Resolve(SemanticModel model, int position, string mockName, INamespaceSymbol? @namespace)
    {
        if (Strip(mockName) is not { } name || !IsEnabled(model.Compilation))
        {
            return null;
        }

        return @namespace is { IsGlobalNamespace: false } ? Find(@namespace, name, model.Compilation) : Lookup(model, position, name);
    }

    // Cheapest checks first. Most static classes that fail only have extension methods, so their attributes are never
    // read.
    public static bool IsEligible(INamedTypeSymbol type, Compilation compilation)
        => type is { IsStatic: true, TypeKind: TypeKind.Class, ContainingType: null, IsGenericType: false, IsFileLocal: false }
            && !SymbolEqualityComparer.Default.Equals(type.ContainingAssembly, compilation.Assembly)
            && compilation.IsSymbolAccessibleWithin(type, compilation.Assembly)
            && IsWritable(type)
            && HasOwnStatics(type, compilation)
            && !IsHidden(type)
            && !IsObsoleteError(type)
            && !IsExperimental(type);

    // FileStaticMock -> File
    private static string? Strip(string mockName)
        => mockName.Length > Suffix.Length && mockName.EndsWith(Suffix, StringComparison.Ordinal)
            ? mockName.Substring(0, mockName.Length - Suffix.Length)
            : null;

    private static INamedTypeSymbol? Find(INamespaceSymbol @namespace, string name, Compilation compilation)
        => @namespace.GetTypeMembers(name, 0) is [var type] && IsEligible(type, compilation) ? type : null;

    private static INamedTypeSymbol? Lookup(SemanticModel model, int position, string name)
    {
        var compilation = model.Compilation;
        var found = model.LookupNamespacesAndTypes(position, name: name).OfType<INamedTypeSymbol>().Where(static t => t.Arity == 0).ToList();
        if (found.Count > 0)
        {
            return found is [var type] && IsEligible(type, compilation) ? type : null;
        }

        // Not in scope yet (no using): the one eligible class of that name, if exactly one
        var candidates = GetReferencedAssemblies(compilation)
            .SelectMany(assembly => GetIndex(assembly, compilation).Types)
            .Where(t => t.Name == name)
            .Distinct<INamedTypeSymbol>(SymbolEqualityComparer.Default)
            .Take(2)
            .ToList();
        return candidates is [var only] ? only : null;
    }

    // Skips references with only extern aliases
    internal static IEnumerable<IAssemblySymbol> GetReferencedAssemblies(Compilation compilation)
    {
        var seen = new HashSet<IAssemblySymbol>(SymbolEqualityComparer.Default);
        foreach (var reference in compilation.References)
        {
            if ((reference.Properties.Aliases.IsEmpty || reference.Properties.Aliases.Contains("global"))
                && compilation.GetAssemblyOrModuleSymbol(reference) is IAssemblySymbol assembly
                && seen.Add(assembly))
            {
                yield return assembly;
            }
        }
    }

    // Only depends on the compilation when it can see the assembly's internals
    private static AssemblyIndex GetIndex(IAssemblySymbol assembly, Compilation compilation)
        => assembly.GivesAccessTo(compilation.Assembly)
            ? AssemblyIndex.Read(assembly, compilation, internals: true)
            : _cache.GetValue(assembly, a => AssemblyIndex.Read(a, compilation, internals: false));

    // No keywords or metadata-only names
    internal static bool IsWritable(INamedTypeSymbol type)
    {
        if (type.MetadataName != type.Name || !IsIdentifier(type.Name))
        {
            return false;
        }

        for (var @namespace = type.ContainingNamespace; @namespace is { IsGlobalNamespace: false }; @namespace = @namespace.ContainingNamespace)
        {
            if (!IsIdentifier(@namespace.Name))
            {
                return false;
            }
        }

        return true;
    }

    private static bool IsIdentifier(string name) => SyntaxFacts.IsValidIdentifier(name) && SyntaxFacts.GetKeywordKind(name) == SyntaxKind.None;

    // An error unless the project opts in
    internal static bool IsExperimental(INamedTypeSymbol type)
        => HasExperimental(type) || HasExperimental(type.ContainingAssembly.GetAttributes()) || HasExperimental(type.ContainingModule.GetAttributes());

    // An error unless the project opts in
    internal static bool HasExperimental(ISymbol symbol) => HasExperimental(symbol.GetAttributes());

    private static bool HasExperimental(ImmutableArray<AttributeData> attributes)
        => attributes.Any(static a => a.AttributeClass?.ToDisplayString() == "System.Diagnostics.CodeAnalysis.ExperimentalAttribute");

    // Doesn't compile even with warnings off
    internal static bool IsObsoleteError(ISymbol symbol)
        => symbol.GetAttributes().Any(static a => a.AttributeClass?.ToDisplayString() == "System.ObsoleteAttribute"
            && a.ConstructorArguments.Length == 2 && a.ConstructorArguments[1].Value is true);

    // Plumbing like Doppelganger.Generated.MockSupport; a mock class would only clutter completion
    internal static bool IsHidden(ISymbol symbol)
        => symbol.GetAttributes().Any(static a => a.AttributeClass?.ToDisplayString() == "System.ComponentModel.EditorBrowsableAttribute"
            && a.ConstructorArguments is [{ Value: _editorBrowsableNever }]);

    // Classes of only extension methods have nothing of their own to mock. The cheap extension check runs before the
    // expensive setup member check.
    private static bool HasOwnStatics(INamedTypeSymbol type, Compilation compilation)
    {
        if (!StaticMembersEmitter.HasSupportedMembers(type))
        {
            return false;
        }

        var implementations = new HashSet<IMethodSymbol>(SymbolEqualityComparer.Default);
        foreach (var block in type.GetTypeMembers().Where(static t => t.IsExtension))
        {
            foreach (var member in block.GetMembers())
            {
                IMethodSymbol?[] accessors = member switch
                {
                    IMethodSymbol method => [method],
                    IPropertySymbol property => [property.GetMethod, property.SetMethod],
                    _ => [],
                };

                foreach (var accessor in accessors)
                {
                    if (accessor?.AssociatedExtensionImplementation is { } implementation)
                    {
                        implementations.Add(implementation.OriginalDefinition);
                    }
                }
            }
        }

        bool IsOwn(ISymbol member) => member switch
        {
            // Generic methods get no setup member, and the extension check reads the signature
            IMethodSymbol { IsStatic: true, MethodKind: MethodKind.Ordinary, IsGenericMethod: false } method => !method.IsExtensionMethod && !implementations.Contains(method.OriginalDefinition),
            IPropertySymbol { IsStatic: true, IsIndexer: false } => true,
            _ => false,
        };

        return type.GetMembers().Any(m => IsOwn(m) && StaticMembersEmitter.IsSupported(m, compilation));
    }

    private sealed class AssemblyIndex(ImmutableArray<INamedTypeSymbol> types, ImmutableArray<StaticClassInfo> classes, ImmutableArray<string> mockNames)
    {
        public ImmutableArray<INamedTypeSymbol> Types { get; } = types;

        public ImmutableArray<StaticClassInfo> Classes { get; } = classes;

        // Types named like a mock class block that mock class from being generated
        public ImmutableArray<string> MockNames { get; } = mockNames;

        public static AssemblyIndex Read(IAssemblySymbol assembly, Compilation compilation, bool internals)
        {
            var types = ImmutableArray.CreateBuilder<INamedTypeSymbol>();
            var mockNames = ImmutableArray.CreateBuilder<string>();
            var namespaces = new Stack<INamespaceSymbol>();
            namespaces.Push(assembly.GlobalNamespace);
            while (namespaces.Count > 0)
            {
                var @namespace = namespaces.Pop();
                foreach (var nested in @namespace.GetNamespaceMembers())
                {
                    namespaces.Push(nested);
                }

                foreach (var type in @namespace.GetTypeMembers())
                {
                    if (!(type.DeclaredAccessibility == Accessibility.Public || (internals && compilation.IsSymbolAccessibleWithin(type, compilation.Assembly))))
                    {
                        continue;
                    }

                    if (type.Name.EndsWith(Suffix, StringComparison.Ordinal))
                    {
                        mockNames.Add(StaticClassInfo.GetFullName(type.ContainingNamespace, type.Name));
                    }

                    if (type.IsStatic && IsEligible(type, compilation))
                    {
                        types.Add(type);
                    }
                }
            }

            return new AssemblyIndex(types.ToImmutable(), [.. types.Select(StaticClassInfo.From)], mockNames.ToImmutable());
        }
    }
}
