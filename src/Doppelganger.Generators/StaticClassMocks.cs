using System.Collections.Immutable;
using System.Runtime.CompilerServices;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace Doppelganger.Generators;

/// <summary>
/// The static classes that get a generated mock class, such as <c>System.IO.FileStaticMock</c> for <c>File</c>, in the
/// class's own namespace: every top-level, non-generic static class of a referenced assembly, the code under test, that
/// the test project can access and that has statics of its own, not only extension methods. The test project's own static
/// classes, such as test data helpers, get none. Static classes can't be type arguments, so they can't use
/// <c>StaticMock&lt;T&gt;</c>. The mock class is generated up front, as a shell; its setup members only for the classes
/// whose mock the project names.
/// </summary>
internal static class StaticClassMocks
{
    public const string Suffix = "StaticMock";

    // The base of the generated mock classes, in Doppelganger.Isolation, which the mock classes need
    private const string _baseTypeName = "Doppelganger.StaticClassMock`1";

    // EditorBrowsableState.Never
    private const int _editorBrowsableNever = 1;

    // The eligible classes of a referenced assembly that gives this compilation no access to its internals, and the
    // names of its public types that end with the suffix. Neither depends on the compilation, and metadata assembly
    // symbols are reused across compilations while the references don't change, so each assembly is read once
    private static readonly ConditionalWeakTable<IAssemblySymbol, AssemblyIndex> _cache = new();

    /// <summary>
    /// Whether mock classes are generated: only with Doppelganger.Isolation, which has their base.
    /// </summary>
    public static bool IsEnabled(Compilation compilation) => compilation.GetTypeByMetadataName(_baseTypeName) is not null;

    /// <summary>
    /// The eligible classes of the compilation's references, ordered by full name. A class whose full name two
    /// assemblies, or an assembly and the project's own source, declare is left out, as is one whose mock class name
    /// is already taken.
    /// </summary>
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
                // Declared by two assemblies, the name is ambiguous
                classes[info.FullName] = classes.ContainsKey(info.FullName) ? null : info;
            }

            taken.UnionWith(index.MockNames);
        }

        var source = compilation.Assembly;
        var sourceNames = source.TypeNames;
        return new([.. classes.Values
            .Where(info => info is not null
                && !taken.Contains(info.FullMockName)
                && !(sourceNames.Contains(info.Name) && source.GetTypeByMetadataName(info.FullName) is not null)
                && !(sourceNames.Contains(info.MockName) && source.GetTypeByMetadataName(info.FullMockName) is not null))
            .Select(static info => info!)
            .OrderBy(static info => info.FullMockName, StringComparer.Ordinal)]);
    }

    /// <summary>
    /// The referenced static class whose mock class <paramref name="identifier"/>, such as <c>FileStaticMock</c>, names, or
    /// null. The mock classes aren't part of the compilation the generator sees, so the name doesn't bind; one that does
    /// names some other symbol.
    /// </summary>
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

        // System.IO.FileStaticMock: in the namespace on the left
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

    /// <summary>
    /// The static class whose mock class is named <paramref name="mockName"/> as written at <paramref name="position"/>,
    /// or null: the class of that name in scope there, or, when there is none, the one eligible class of that name.
    /// <paramref name="namespace"/> is the namespace the name was qualified with, if any.
    /// </summary>
    public static INamedTypeSymbol? Resolve(SemanticModel model, int position, string mockName, INamespaceSymbol? @namespace)
    {
        if (Strip(mockName) is not { } name || !IsEnabled(model.Compilation))
        {
            return null;
        }

        return @namespace is { IsGlobalNamespace: false } ? Find(@namespace, name, model.Compilation) : Lookup(model, position, name);
    }

    /// <summary>
    /// Whether <paramref name="type"/> gets a mock class: a top-level, non-generic static class of a referenced assembly
    /// that the compilation can access, with a name C# can write, not experimental, obsolete as an error or hidden from
    /// IntelliSense, with at least one static that gets a setup member and isn't an extension.
    /// </summary>
    /// <remarks>
    /// The checks go cheapest first. Most static classes that get none only have extension methods, which their members
    /// show, so the attributes of those are never read.
    /// </remarks>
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

        // Not in scope, as before its using is added: the one eligible class of that name, if there is exactly one
        var candidates = GetReferencedAssemblies(compilation)
            .SelectMany(assembly => GetIndex(assembly, compilation).Types)
            .Where(t => t.Name == name)
            .Distinct<INamedTypeSymbol>(SymbolEqualityComparer.Default)
            .Take(2)
            .ToList();
        return candidates is [var only] ? only : null;
    }

    // The assemblies of the references visible in the global namespace: one with only extern aliases isn't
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

    // Which types of an assembly are accessible depends on the compilation only when it can see the assembly's internals
    private static AssemblyIndex GetIndex(IAssemblySymbol assembly, Compilation compilation)
        => assembly.GivesAccessTo(compilation.Assembly)
            ? AssemblyIndex.Read(assembly, compilation, internals: true)
            : _cache.GetValue(assembly, a => AssemblyIndex.Read(a, compilation, internals: false));

    // The names of the namespace and class can be written in C#: no keywords and no metadata names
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

    // Naming an experimental type is an error unless the project opts in
    internal static bool IsExperimental(INamedTypeSymbol type)
        => HasExperimental(type) || HasExperimental(type.ContainingAssembly.GetAttributes()) || HasExperimental(type.ContainingModule.GetAttributes());

    // Using a member marked experimental is an error unless the project opts in
    internal static bool HasExperimental(ISymbol symbol) => HasExperimental(symbol.GetAttributes());

    private static bool HasExperimental(ImmutableArray<AttributeData> attributes)
        => attributes.Any(static a => a.AttributeClass?.ToDisplayString() == "System.Diagnostics.CodeAnalysis.ExperimentalAttribute");

    // Naming a type or member marked [Obsolete(..., true)] doesn't compile, even with warnings off
    internal static bool IsObsoleteError(ISymbol symbol)
        => symbol.GetAttributes().Any(static a => a.AttributeClass?.ToDisplayString() == "System.ObsoleteAttribute"
            && a.ConstructorArguments.Length == 2 && a.ConstructorArguments[1].Value is true);

    // [EditorBrowsable(EditorBrowsableState.Never)] marks plumbing, such as Doppelganger.Generated.MockSupport, whose mock
    // class would only clutter completion
    internal static bool IsHidden(ISymbol symbol)
        => symbol.GetAttributes().Any(static a => a.AttributeClass?.ToDisplayString() == "System.ComponentModel.EditorBrowsableAttribute"
            && a.ConstructorArguments is [{ Value: _editorBrowsableNever }]);

    // A class of only extension methods, classic or in extension blocks, has nothing to mock on its own. Whether a member
    // is an extension is told apart before the costlier check of whether it gets a setup member, which stops at the first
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
            // A generic method gets no setup member, and telling whether a method is an extension reads its signature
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

        // Full names of the accessible types named like a mock class, which keep that mock class from being generated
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
