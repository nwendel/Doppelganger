using System.Collections.Concurrent;
using System.Collections.Immutable;
using System.Runtime.CompilerServices;
using Microsoft.CodeAnalysis;

namespace Doppelganger.Generators;

/// <summary>
/// Finds the extension methods that apply to a mocked type: every classic <c>this</c> extension method, and every
/// instance method and property of a C# 14 extension block, declared in a top-level, non-generic static class of a
/// referenced assembly that the project can access, whether or not a <c>using</c> brings it into scope. The test file
/// usually doesn't call the extension method itself, the code under test does, so a <c>using</c> for it would look
/// unused. The project's own extension methods, such as test helpers, are not included, as for static class mocks.
/// </summary>
/// <remarks>
/// <para>
/// The work is split by what it depends on. Each referenced assembly is read once for its extension members, indexed by
/// the definition of their receiver type, such as <c>IEnumerable&lt;T&gt;</c>, and kept while the assembly symbol is
/// (see <see cref="StaticClassMocks"/> for why that is as long as the reference doesn't change). The extensions of one
/// receiver type, such as <c>IEnumerable&lt;int&gt;</c>, are worked out from those indexes and kept, by the receiver's
/// name, for as long as the compilation has the same referenced assemblies and assembly name; one that involves a type
/// declared in the project is worked out again for every compilation. A mocked type's extensions are those of the
/// receiver types it converts to, put together for each compilation.
/// </para>
/// </remarks>
internal static class ExtensionIndex
{
    private static readonly ConditionalWeakTable<IAssemblySymbol, AssemblyExtensions> _assemblies = new();

    // Stands for an assembly symbol in a context, so a context doesn't keep the assembly alive
    private static readonly ConditionalWeakTable<IAssemblySymbol, object> _tokens = new();

    private static readonly ConditionalWeakTable<Compilation, Scope> _scopes = new();

    // The extensions of a receiver type that only involves types of referenced assemblies, by its name
    private static readonly ConcurrentDictionary<string, Entry> _receivers = new(StringComparer.Ordinal);

    /// <summary>
    /// The extensions that apply to <paramref name="mocked"/> in <paramref name="compilation"/>, for each receiver type
    /// it converts to that has any, with <paramref name="create"/> making each receiver's model from its extensions.
    /// </summary>
    public static ImmutableArray<TReceiver> Get<TReceiver>(INamedTypeSymbol mocked, Compilation compilation, Func<INamedTypeSymbol, IReadOnlyList<Extension>, Compilation, TReceiver?> create)
        where TReceiver : class
    {
        var scope = _scopes.GetValue(compilation, static c => new Scope(c));
        var result = ImmutableArray.CreateBuilder<TReceiver>();
        foreach (var receiver in GetReceivers(mocked, compilation))
        {
            var key = receiver.ToDisplayString(SymbolDisplayFormat.FullyQualifiedFormat);
            object? value;
            if (IsFromReferences(receiver, compilation.Assembly))
            {
                // Kept across compilations, which give the same value while they have the same references
                if (_receivers.TryGetValue(key, out var entry) && entry.Context.Equals(scope.Context))
                {
                    value = entry.Value;
                }
                else
                {
                    value = scope.Receivers.GetOrAdd(key, _ => create(receiver, Find(receiver, compilation, scope), compilation));
                    _receivers[key] = new Entry(scope.Context, value);
                }
            }
            else
            {
                value = scope.Receivers.GetOrAdd(key, _ => create(receiver, Find(receiver, compilation, scope), compilation));
            }

            if (value is TReceiver found)
            {
                result.Add(found);
            }
        }

        return result.ToImmutable();
    }

    /// <summary>
    /// The extensions of the referenced assemblies whose receiver unifies with <paramref name="receiver"/>, constructed
    /// with the type arguments that gives, that a setup member can be generated for. Of extensions with the same name and
    /// parameters, C# prefers the one with the fewest type parameters, so only those are kept; one with the signature of a
    /// member of the receiver itself is left out, as the member wins. Several that are still left for one name and
    /// signature are duplicates, for the caller to choose between.
    /// </summary>
    private static List<Extension> Find(INamedTypeSymbol receiver, Compilation compilation, Scope scope)
    {
        var key = GetKey(receiver);
        var found = new List<Extension>();
        foreach (var assembly in scope.Assemblies)
        {
            if (!scope.GetIndex(assembly).ByReceiver.TryGetValue(key, out var candidates))
            {
                continue;
            }

            foreach (var candidate in candidates)
            {
                if (Unify(candidate.Receiver, receiver, candidate.TypeParameters) is not { } typeArguments)
                {
                    continue;
                }

                // A block member's implementation has the block's type parameters as its own
                if (candidate.Implementation.TypeParameters.Length != typeArguments.Length)
                {
                    continue;
                }

                var constructed = typeArguments.IsEmpty ? candidate.Implementation : candidate.Implementation.Construct([.. typeArguments]);
                var extension = new Extension(receiver, candidate.Class, candidate.Member.Name, constructed, candidate.Member is IPropertySymbol, candidate.TypeParameters.Length);
                if (IsSupported(extension, candidate.Member, compilation))
                {
                    found.Add(extension);
                }
            }
        }

        var own = new List<ISymbol>(receiver.GetMembers());
        own.AddRange(receiver.AllInterfaces.SelectMany(static i => i.GetMembers()));
        return [.. found
            .Where(e => !own.Any(m => !m.IsStatic && m.Name == e.Name && (e.IsProperty ? m is IPropertySymbol : m is IMethodSymbol method && SameParameters(method.Parameters, e.Parameters))))
            .GroupBy(static e => (e.IsProperty, e.Name, Signature: e.Signature))
            .SelectMany(static g =>
            {
                var fewest = g.Min(static e => e.TypeParameterCount);
                return g.Where(e => e.TypeParameterCount == fewest);
            })];
    }

    /// <summary>
    /// The types whose extensions apply to a mocked type: itself, its interfaces and base types, and object.
    /// </summary>
    private static IEnumerable<INamedTypeSymbol> GetReceivers(INamedTypeSymbol type, Compilation compilation)
    {
        var receivers = new List<INamedTypeSymbol> { type };
        receivers.AddRange(type.AllInterfaces);
        for (var current = type.BaseType; current is not null; current = current.BaseType)
        {
            receivers.Add(current);
        }

        receivers.Add(compilation.GetSpecialType(SpecialType.System_Object));
        return receivers
            .Where(r => !ContainsTypeParameter(r) && compilation.IsSymbolAccessibleWithin(r, compilation.Assembly))
            .Distinct<INamedTypeSymbol>(SymbolEqualityComparer.Default);
    }

    // Whether no type of the receiver, its type arguments included, is declared in the project, whose types are new
    // symbols, and may have changed, in every compilation
    private static bool IsFromReferences(ITypeSymbol type, IAssemblySymbol source) => type switch
    {
        IArrayTypeSymbol array => IsFromReferences(array.ElementType, source),
        INamedTypeSymbol named => !SymbolEqualityComparer.Default.Equals(named.ContainingAssembly, source)
            && named.TypeArguments.All(t => IsFromReferences(t, source))
            && (named.ContainingType is not { } containing || IsFromReferences(containing, source)),
        _ => true,
    };

    // The definition of a receiver type, by which the extensions of an assembly are indexed
    private static string GetKey(INamedTypeSymbol type) => type.OriginalDefinition.ToDisplayString(SymbolDisplayFormat.FullyQualifiedFormat);

    // Accessible, callable, not hidden or experimental, satisfying its constraints, with a signature the mock can box,
    // and few enough parameters for a Func with the receiver
    private static bool IsSupported(Extension extension, ISymbol member, Compilation compilation)
    {
        var method = extension.Implementation;
        var parameters = extension.Parameters;
        return compilation.IsSymbolAccessibleWithin(method, compilation.Assembly)
            && parameters.Length < 16
            && parameters.All(static p => p.RefKind == RefKind.None)
            && SourceGeneration.Signatures.IsSupported(method.ReturnType, method.ReturnsByRef || method.ReturnsByRefReadonly, parameters)
            && !StaticClassMocks.IsObsoleteError(method.OriginalDefinition)
            && !StaticClassMocks.IsObsoleteError(member)
            && !StaticClassMocks.IsHidden(member)
            && !StaticClassMocks.HasExperimental(member)
            && SatisfiesConstraints(method, compilation);
    }

    private static bool SameParameters(ImmutableArray<IParameterSymbol> x, ImmutableArray<IParameterSymbol> y)
        => x.Length == y.Length && x.Zip(y, static (a, b) => SymbolEqualityComparer.Default.Equals(a.Type, b.Type) && a.RefKind == b.RefKind).All(static same => same);

    private static bool SatisfiesConstraints(IMethodSymbol method, Compilation compilation)
    {
        if (!method.IsGenericMethod)
        {
            return true;
        }

        var typeParameters = method.OriginalDefinition.TypeParameters;
        var map = new Dictionary<ITypeSymbol, ITypeSymbol>(SymbolEqualityComparer.Default);
        foreach (var (parameter, argument) in typeParameters.Zip(method.TypeArguments, static (p, a) => (p, a)))
        {
            map[parameter] = argument;
        }

        foreach (var (parameter, argument) in typeParameters.Zip(method.TypeArguments, static (p, a) => (p, a)))
        {
            if ((parameter.HasReferenceTypeConstraint && !argument.IsReferenceType)
                || (parameter.HasValueTypeConstraint && !argument.IsValueType)
                || (parameter.HasUnmanagedTypeConstraint && !argument.IsUnmanagedType)
                || parameter.ConstraintTypes.Any(c => !SatisfiesConstraintType(argument, Substitute(c, map, compilation), compilation)))
            {
                return false;
            }
        }

        return true;
    }

    // A constraint type is satisfied through an identity, reference or boxing conversion, not a user-defined one: JToken
    // converts from int, but int doesn't satisfy where T : JToken
    private static bool SatisfiesConstraintType(ITypeSymbol argument, ITypeSymbol constraint, Compilation compilation)
    {
        var conversion = compilation.ClassifyCommonConversion(argument, constraint);
        return conversion.IsImplicit && !conversion.IsUserDefined && !conversion.IsNumeric && !conversion.IsNullable;
    }

    private static ITypeSymbol Substitute(ITypeSymbol type, Dictionary<ITypeSymbol, ITypeSymbol> map, Compilation compilation) => type switch
    {
        ITypeParameterSymbol when map.TryGetValue(type, out var argument) => argument,
        IArrayTypeSymbol array => compilation.CreateArrayTypeSymbol(Substitute(array.ElementType, map, compilation), array.Rank),
        INamedTypeSymbol { IsGenericType: true } named => named.OriginalDefinition.Construct([.. named.TypeArguments.Select(t => Substitute(t, map, compilation))]),
        _ => type,
    };

    /// <summary>
    /// The type arguments for <paramref name="typeParameters"/> that make <paramref name="pattern"/>, an extension's
    /// receiver type, the same as <paramref name="receiver"/>, or null when there are none, or some type parameter is not
    /// in the pattern.
    /// </summary>
    private static ImmutableArray<ITypeSymbol>? Unify(INamedTypeSymbol pattern, INamedTypeSymbol receiver, ImmutableArray<ITypeParameterSymbol> typeParameters)
    {
        var map = new Dictionary<ITypeParameterSymbol, ITypeSymbol>(SymbolEqualityComparer.Default);
        if (!Unify(pattern, receiver, typeParameters, map) || typeParameters.Any(p => !map.ContainsKey(p)))
        {
            return null;
        }

        return [.. typeParameters.Select(p => map[p])];
    }

    private static bool Unify(ITypeSymbol pattern, ITypeSymbol actual, ImmutableArray<ITypeParameterSymbol> typeParameters, Dictionary<ITypeParameterSymbol, ITypeSymbol> map)
    {
        if (pattern is ITypeParameterSymbol parameter && typeParameters.Contains(parameter, SymbolEqualityComparer.Default))
        {
            if (map.TryGetValue(parameter, out var bound))
            {
                return SymbolEqualityComparer.Default.Equals(bound, actual);
            }

            map.Add(parameter, actual);
            return true;
        }

        return (pattern, actual) switch
        {
            (IArrayTypeSymbol x, IArrayTypeSymbol y) => x.Rank == y.Rank && Unify(x.ElementType, y.ElementType, typeParameters, map),
            (INamedTypeSymbol { IsGenericType: true } x, INamedTypeSymbol { IsGenericType: true } y)
                => SymbolEqualityComparer.Default.Equals(x.OriginalDefinition, y.OriginalDefinition)
                    && x.TypeArguments.Zip(y.TypeArguments, (a, b) => Unify(a, b, typeParameters, map)).ToList().All(static unified => unified),
            _ => SymbolEqualityComparer.Default.Equals(pattern, actual),
        };
    }

    private static bool ContainsTypeParameter(ITypeSymbol type) => type switch
    {
        ITypeParameterSymbol => true,
        IArrayTypeSymbol array => ContainsTypeParameter(array.ElementType),
        INamedTypeSymbol named => named.TypeArguments.Any(ContainsTypeParameter) || (named.ContainingType is { } containing && ContainsTypeParameter(containing)),
        _ => false,
    };

    /// <summary>
    /// An extension member that applies to <paramref name="Receiver"/>: a method, or a property for its getter, of
    /// <paramref name="Class"/>, with the static method that implements it, constructed for the receiver.
    /// </summary>
    internal sealed record Extension(INamedTypeSymbol Receiver, INamedTypeSymbol Class, string Name, IMethodSymbol Implementation, bool IsProperty, int TypeParameterCount)
    {
        /// <summary>The parameters after the receiver.</summary>
        public ImmutableArray<IParameterSymbol> Parameters => Implementation.Parameters.RemoveAt(0);

        /// <summary>The types of the parameters after the receiver, which tell overloads apart.</summary>
        public string Signature => string.Join(",", Parameters.Select(static p => p.Type.ToDisplayString()));
    }

    // An extension member of an assembly, before it is matched with a receiver: the pattern its receiver must unify with,
    // and the type parameters that may take part
    private sealed record Candidate(INamedTypeSymbol Class, ISymbol Member, IMethodSymbol Implementation, INamedTypeSymbol Receiver, ImmutableArray<ITypeParameterSymbol> TypeParameters);

    private sealed record Entry(Context Context, object? Value);

    // What of the compilation a receiver's extensions depend on: its assembly name, which decides what internals it can
    // see, and its referenced assemblies, each by a token that stands for the symbol
    private sealed class Context(string assembly, ImmutableArray<object> assemblies) : IEquatable<Context>
    {
        public bool Equals(Context? other)
            => other is not null && other.Assembly == Assembly && other.Assemblies.Length == Assemblies.Length
                && Assemblies.Zip(other.Assemblies, static (x, y) => ReferenceEquals(x, y)).All(static same => same);

        public override bool Equals(object? obj) => Equals(obj as Context);

        public override int GetHashCode() => StringComparer.Ordinal.GetHashCode(Assembly);

        private string Assembly { get; } = assembly;

        private ImmutableArray<object> Assemblies { get; } = assemblies;
    }

    // What one compilation has worked out
    private sealed class Scope
    {
        private readonly Compilation _compilation;
        private readonly ConcurrentDictionary<IAssemblySymbol, AssemblyExtensions> _indexes = new(SymbolEqualityComparer.Default);

        public Scope(Compilation compilation)
        {
            _compilation = compilation;
            Assemblies = [.. StaticClassMocks.GetReferencedAssemblies(compilation).Where(static a => a.MightContainExtensionMethods)];
            Context = new Context(
                compilation.Assembly.Identity.GetDisplayName(fullKey: true),
                [.. StaticClassMocks.GetReferencedAssemblies(compilation).Select(static a => _tokens.GetValue(a, static _ => new object()))]);
        }

        public ImmutableArray<IAssemblySymbol> Assemblies { get; }

        public Context Context { get; }

        public ConcurrentDictionary<string, object?> Receivers { get; } = new(StringComparer.Ordinal);

        // Which members of an assembly are accessible depends on the compilation only when it can see its internals
        public AssemblyExtensions GetIndex(IAssemblySymbol assembly)
            => assembly.GivesAccessTo(_compilation.Assembly)
                ? _indexes.GetOrAdd(assembly, a => AssemblyExtensions.Read(a, _compilation, internals: true))
                : _assemblies.GetValue(assembly, a => AssemblyExtensions.Read(a, _compilation, internals: false));
    }

    // The extension members of one assembly, by the definition of their receiver type
    private sealed class AssemblyExtensions(Dictionary<string, List<Candidate>> byReceiver)
    {
        public Dictionary<string, List<Candidate>> ByReceiver { get; } = byReceiver;

        public static AssemblyExtensions Read(IAssemblySymbol assembly, Compilation compilation, bool internals)
        {
            var byReceiver = new Dictionary<string, List<Candidate>>(StringComparer.Ordinal);
            void Add(Candidate candidate)
            {
                var key = GetKey(candidate.Receiver);
                if (!byReceiver.TryGetValue(key, out var list))
                {
                    list = [];
                    byReceiver.Add(key, list);
                }

                list.Add(candidate);
            }

            bool IsVisible(ISymbol symbol) => symbol.DeclaredAccessibility == Accessibility.Public
                || (internals && compilation.IsSymbolAccessibleWithin(symbol, compilation.Assembly));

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
                    if (type is not { IsStatic: true, TypeKind: TypeKind.Class, IsGenericType: false, MightContainExtensionMethods: true }
                        || !IsVisible(type)
                        || !StaticClassMocks.IsWritable(type)
                        || StaticClassMocks.IsHidden(type)
                        || StaticClassMocks.IsObsoleteError(type)
                        || StaticClassMocks.IsExperimental(type))
                    {
                        continue;
                    }

                    ReadClass(type, IsVisible, Add);
                }
            }

            return new AssemblyExtensions(byReceiver);
        }

        // A receiver that is a type parameter, a value type or an array never unifies with a mocked type: the mock can't
        // tell a type parameter's calls apart, and mocked types are classes, interfaces and delegates
        private static void ReadClass(INamedTypeSymbol type, Func<ISymbol, bool> isVisible, Action<Candidate> add)
        {
            // The methods that implement extension block members, which metadata also shows as classic extension methods
            var implementations = new HashSet<IMethodSymbol>(SymbolEqualityComparer.Default);
            foreach (var block in type.GetTypeMembers().Where(static t => t.IsExtension))
            {
                foreach (var member in block.GetMembers())
                {
                    if (GetImplementation(member) is not { } implementation)
                    {
                        continue;
                    }

                    implementations.Add(implementation.OriginalDefinition);
                    if (block.ExtensionParameter is { RefKind: RefKind.None, Type: INamedTypeSymbol { IsValueType: false } receiver }
                        && !member.IsStatic
                        && member is IMethodSymbol { MethodKind: MethodKind.Ordinary, IsGenericMethod: false } or IPropertySymbol { IsIndexer: false }
                        && isVisible(member))
                    {
                        add(new Candidate(type, member, implementation.OriginalDefinition, receiver, block.TypeParameters));
                    }
                }
            }

            foreach (var member in type.GetMembers())
            {
                if (member is IMethodSymbol { IsExtensionMethod: true, MethodKind: MethodKind.Ordinary } method
                    && method.Parameters[0] is { RefKind: RefKind.None, Type: INamedTypeSymbol { IsValueType: false } receiver }
                    && !implementations.Contains(method)
                    && isVisible(method))
                {
                    add(new Candidate(type, method, method, receiver, method.TypeParameters));
                }
            }
        }

        // The static method that implements an extension block's method or property getter, as compiled
        private static IMethodSymbol? GetImplementation(ISymbol member) => member switch
        {
            IMethodSymbol { MethodKind: MethodKind.Ordinary } method => method.AssociatedExtensionImplementation,
            IPropertySymbol { GetMethod: { } getter } => getter.AssociatedExtensionImplementation,
            _ => null,
        };
    }
}
