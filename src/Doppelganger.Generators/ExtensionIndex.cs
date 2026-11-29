using System.Collections.Concurrent;
using System.Collections.Immutable;
using System.Runtime.CompilerServices;
using Microsoft.CodeAnalysis;

namespace Doppelganger.Generators;

// Classic and C# 14 block extension members from accessible top-level, non-generic static classes in referenced
// assemblies, with or without a using (the code under test calls them, not the test, so a using would look unused). The
// project's own extensions aren't included. Static members of non-generic blocks are indexed apart, by the exact type
// they're declared for, for static mocks (see GetStatic).
//
// Caching: each assembly is read once and indexed by receiver definition (e.g. IEnumerable<T>), kept as long as the
// assembly symbol (see StaticClassMocks). Extensions of a receiver (e.g. IEnumerable<int>) are kept by name while the
// references and assembly name stay the same; receivers involving project types are redone every compilation.
internal static class ExtensionIndex
{
    private static readonly ConditionalWeakTable<IAssemblySymbol, AssemblyExtensions> _assemblies = new();

    // So a context doesn't keep the assembly alive
    private static readonly ConditionalWeakTable<IAssemblySymbol, object> _tokens = new();

    private static readonly ConditionalWeakTable<Compilation, Scope> _scopes = new();

    // Receivers that only involve referenced types, by name
    private static readonly ConcurrentDictionary<string, Entry> _receivers = new(StringComparer.Ordinal);

    // Referenced types with static extension members, by name
    private static readonly ConcurrentDictionary<string, Entry> _staticTypes = new(StringComparer.Ordinal);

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
                // Same references, same value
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

    // The static extension members declared for exactly this type, for a static mock. Cached like Get. Referenced
    // assemblies can't declare any for the project's own types.
    public static TValue? GetStatic<TValue>(INamedTypeSymbol extended, Compilation compilation, Func<INamedTypeSymbol, IReadOnlyList<StaticExtension>, Compilation, TValue?> create)
        where TValue : class
    {
        if (!IsFromReferences(extended, compilation.Assembly))
        {
            return create(extended, [], compilation);
        }

        var scope = _scopes.GetValue(compilation, static c => new Scope(c));
        var key = GetKey(extended);
        if (_staticTypes.TryGetValue(key, out var entry) && entry.Context.Equals(scope.Context))
        {
            return entry.Value as TValue;
        }

        var value = scope.StaticTypes.GetOrAdd(key, _ => create(extended, FindStatic(extended, compilation, scope), compilation));
        _staticTypes[key] = new Entry(scope.Context, value);
        return value as TValue;
    }

    // A member with the name and parameters of one of the type's own statics can't be called through the type: the own
    // static wins. What's left with the same signature are duplicates for the caller to resolve.
    private static List<StaticExtension> FindStatic(INamedTypeSymbol extended, Compilation compilation, Scope scope)
    {
        var key = GetKey(extended);
        var found = new List<StaticExtension>();
        foreach (var assembly in scope.Assemblies)
        {
            if (!scope.GetIndex(assembly).ByExtendedType.TryGetValue(key, out var candidates))
            {
                continue;
            }

            foreach (var candidate in candidates)
            {
                if (!SymbolEqualityComparer.Default.Equals(candidate.Extended, extended))
                {
                    continue;
                }

                var extension = candidate.Member switch
                {
                    IMethodSymbol method => new StaticExtension(candidate.Class, method, method.AssociatedExtensionImplementation, null, null),
                    IPropertySymbol property => new StaticExtension(candidate.Class, property, null, Accessible(property.GetMethod, compilation), property.SetMethod is { IsInitOnly: false } setter ? Accessible(setter, compilation) : null),
                    _ => null,
                };

                if (extension is not null && IsSupported(extension, compilation))
                {
                    found.Add(extension);
                }
            }
        }

        var own = new List<ISymbol>();
        for (var type = extended; type is not null; type = type.BaseType)
        {
            own.AddRange(type.GetMembers().Where(m => m.IsStatic && m is not INamedTypeSymbol && compilation.IsSymbolAccessibleWithin(m, compilation.Assembly)));
        }

        return [.. found.Where(e => !own.Any(m => m.Name == e.Name && (e.IsProperty || m is not IMethodSymbol || (m is IMethodSymbol { MethodKind: MethodKind.Ordinary } method && SameParameters(method.Parameters, e.Parameters)))))];
    }

    // The accessor's implementation method, when the project can call it
    private static IMethodSymbol? Accessible(IMethodSymbol? accessor, Compilation compilation)
        => accessor?.AssociatedExtensionImplementation is { } implementation && compilation.IsSymbolAccessibleWithin(implementation, compilation.Assembly) ? implementation : null;

    // Like a type's own statics (see StaticMembersEmitter.IsSupported), checked on the implementation methods
    private static bool IsSupported(StaticExtension extension, Compilation compilation)
    {
        var member = extension.Member;
        IMethodSymbol?[] implementations = [extension.Implementation, extension.Getter, extension.Setter];
        if (extension.IsProperty ? extension.Getter is null && extension.Setter is null : extension.Implementation is not { } method || !compilation.IsSymbolAccessibleWithin(method, compilation.Assembly))
        {
            return false;
        }

        return implementations.OfType<IMethodSymbol>().All(static i => i.Parameters.Length < 16 && SourceGeneration.Signatures.IsSupported(i))
            && !StaticClassMocks.IsObsoleteError(member)
            && !StaticClassMocks.IsHidden(member)
            && !StaticClassMocks.HasExperimental(member)
            && implementations.OfType<IMethodSymbol>().All(static i => !StaticClassMocks.IsObsoleteError(i) && !StaticClassMocks.IsHidden(i) && !StaticClassMocks.HasExperimental(i));
    }

    // C# prefers the fewest type parameters among same-signature extensions, so only those are kept. Ones matching a
    // member of the receiver lose to the member. What's left with the same signature are duplicates for the caller to
    // resolve.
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
        var extensions = found
            .Where(e => !own.Any(m => !m.IsStatic && m.Name == e.Name && (e.IsProperty ? m is IPropertySymbol : m is IMethodSymbol method && SameParameters(method.Parameters, e.Parameters))))
            .GroupBy(static e => (e.IsProperty, e.Name, Signature: e.Signature))
            .SelectMany(static g =>
            {
                var fewest = g.Min(static e => e.TypeParameterCount);
                return g.Where(e => e.TypeParameterCount == fewest);
            });
        return [.. extensions];
    }

    // Itself, its interfaces and base types, and object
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

    // Project types are new symbols every compilation
    private static bool IsFromReferences(ITypeSymbol type, IAssemblySymbol source) => type switch
    {
        IArrayTypeSymbol array => IsFromReferences(array.ElementType, source),
        INamedTypeSymbol named => !SymbolEqualityComparer.Default.Equals(named.ContainingAssembly, source)
            && named.TypeArguments.All(t => IsFromReferences(t, source))
            && (named.ContainingType is not { } containing || IsFromReferences(containing, source)),
        _ => true,
    };

    private static string GetKey(INamedTypeSymbol type) => type.OriginalDefinition.ToDisplayString(SymbolDisplayFormat.FullyQualifiedFormat);

    // Also needs few enough parameters for a Func with the receiver
    private static bool IsSupported(Extension extension, ISymbol member, Compilation compilation)
    {
        var method = extension.Implementation;
        var parameters = extension.Parameters;
        return compilation.IsSymbolAccessibleWithin(method, compilation.Assembly)
            && parameters.Length < 16
            && SourceGeneration.Signatures.IsSupported(method.ReturnType, method.ReturnsByRef || method.ReturnsByRefReadonly, parameters)
            && !StaticClassMocks.IsObsoleteError(method.OriginalDefinition)
            && !StaticClassMocks.IsObsoleteError(member)
            && !StaticClassMocks.IsHidden(member)
            && !StaticClassMocks.HasExperimental(member)
            && SatisfiesConstraints(method, compilation);
    }

    // Tells overloads apart: one by value and one by reference can have the same types
    public static string FormatSignature(ImmutableArray<IParameterSymbol> parameters)
        => string.Join(",", parameters.Select(static p => (p.RefKind == RefKind.None ? string.Empty : "&") + p.Type.ToDisplayString()));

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

    // Identity, reference or boxing only. JToken converts from int, but int doesn't satisfy where T : JToken.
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

    // Null when there's no match, or a type parameter doesn't appear in the pattern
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

    // A method, or a property for its getter, with the implementing static method constructed for the receiver
    internal sealed record Extension(INamedTypeSymbol Receiver, INamedTypeSymbol Class, string Name, IMethodSymbol Implementation, bool IsProperty, int TypeParameterCount)
    {
        public ImmutableArray<IParameterSymbol> Parameters => Implementation.Parameters.RemoveAt(0);

        public string Signature => FormatSignature(Parameters);
    }

    // A static method with its implementation, or a static property with the implementations of its accessors that
    // the project can call
    internal sealed record StaticExtension(INamedTypeSymbol Class, ISymbol Member, IMethodSymbol? Implementation, IMethodSymbol? Getter, IMethodSymbol? Setter)
    {
        public string Name => Member.Name;

        public bool IsProperty => Member is IPropertySymbol;

        public ImmutableArray<IParameterSymbol> Parameters => Implementation?.Parameters ?? [];

        public string Signature => FormatSignature(Parameters);
    }

    // A static member of a non-generic block, for the type it extends
    private sealed record StaticCandidate(INamedTypeSymbol Class, ISymbol Member, INamedTypeSymbol Extended);

    // Before matching a receiver
    private sealed record Candidate(INamedTypeSymbol Class, ISymbol Member, IMethodSymbol Implementation, INamedTypeSymbol Receiver, ImmutableArray<ITypeParameterSymbol> TypeParameters);

    private sealed record Entry(Context Context, object? Value);

    // Assembly name (decides which internals are visible) and referenced assemblies, each as a token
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

    // Per compilation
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

        public ConcurrentDictionary<string, object?> StaticTypes { get; } = new(StringComparer.Ordinal);

        // Only depends on the compilation when it can see the assembly's internals
        public AssemblyExtensions GetIndex(IAssemblySymbol assembly)
            => assembly.GivesAccessTo(_compilation.Assembly)
                ? _indexes.GetOrAdd(assembly, a => AssemblyExtensions.Read(a, _compilation, internals: true))
                : _assemblies.GetValue(assembly, a => AssemblyExtensions.Read(a, _compilation, internals: false));
    }

    // Instance members by receiver definition, static members by the exact type they're declared for
    private sealed class AssemblyExtensions(Dictionary<string, List<Candidate>> byReceiver, Dictionary<string, List<StaticCandidate>> byExtendedType)
    {
        public Dictionary<string, List<Candidate>> ByReceiver { get; } = byReceiver;

        public Dictionary<string, List<StaticCandidate>> ByExtendedType { get; } = byExtendedType;

        public static AssemblyExtensions Read(IAssemblySymbol assembly, Compilation compilation, bool internals)
        {
            var byReceiver = new Dictionary<string, List<Candidate>>(StringComparer.Ordinal);
            var byExtendedType = new Dictionary<string, List<StaticCandidate>>(StringComparer.Ordinal);
            void Add<TCandidate>(Dictionary<string, List<TCandidate>> index, string key, TCandidate candidate)
            {
                if (!index.TryGetValue(key, out var list))
                {
                    list = [];
                    index.Add(key, list);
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

                    ReadClass(type, IsVisible, c => Add(byReceiver, GetKey(c.Receiver), c), c => Add(byExtendedType, GetKey(c.Extended), c));
                }
            }

            return new AssemblyExtensions(byReceiver, byExtendedType);
        }

        // Type parameters, value types and arrays never unify with a mocked type (always a class, interface or
        // delegate). Static members go to their own index, by exact type: any named type, value types too.
        private static void ReadClass(INamedTypeSymbol type, Func<ISymbol, bool> isVisible, Action<Candidate> add, Action<StaticCandidate> addStatic)
        {
            // Metadata also shows block members' implementations as classic extension methods
            var implementations = new HashSet<IMethodSymbol>(SymbolEqualityComparer.Default);
            foreach (var block in type.GetTypeMembers().Where(static t => t.IsExtension))
            {
                foreach (var member in block.GetMembers())
                {
                    if (member.IsStatic)
                    {
                        if (block is { IsGenericType: false, ExtensionParameter.Type: INamedTypeSymbol { IsGenericType: false, ContainingType: null or { IsGenericType: false } } extended }
                            && member is IMethodSymbol { MethodKind: MethodKind.Ordinary, IsGenericMethod: false } or IPropertySymbol { IsIndexer: false }
                            && isVisible(member))
                        {
                            addStatic(new StaticCandidate(type, member, extended));
                        }

                        continue;
                    }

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

        // As compiled
        private static IMethodSymbol? GetImplementation(ISymbol member) => member switch
        {
            IMethodSymbol { MethodKind: MethodKind.Ordinary } method => method.AssociatedExtensionImplementation,
            IPropertySymbol { GetMethod: { } getter } => getter.AssociatedExtensionImplementation,
            _ => null,
        };
    }
}
