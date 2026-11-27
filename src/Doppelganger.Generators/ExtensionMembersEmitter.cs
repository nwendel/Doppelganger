using System.Collections.Immutable;
using System.Text;
using Microsoft.CodeAnalysis;

namespace Doppelganger.Generators;

/// <summary>
/// Emits setup members for the extension methods of the classes that <c>[assembly: MockExtensions(typeof(...))]</c>
/// declares (Doppelganger.Isolation's attribute), for the mocked types they apply to. Each extension goes on
/// <c>IMockedMembers&lt;TReceiver&gt;</c> for the receiver type it applies to, as the mocked type's own interfaces do, so
/// a <c>Mock&lt;IList&lt;int&gt;&gt;</c> gets <c>Any()</c> from <c>Enumerable.Any&lt;TSource&gt;(IEnumerable&lt;TSource&gt;)</c>
/// through <c>IEnumerable&lt;int&gt;</c>. Also emits the registration of the extensions that Setup and Verify lambdas
/// name, which a mock records from its creation. The text is in <c>Templates/ExtensionMembers.scriban</c>.
/// </summary>
/// <remarks>
/// <para>
/// Classic <c>this</c> extension methods and the instance methods and properties of C# 14 extension blocks are included,
/// generic ones when unifying the receiver with the mocked type, one of its interfaces or base types gives all their type
/// arguments. Extensions whose receiver is a type parameter or a value type, static extension members, operators, by-reference
/// parameters and the signatures a mock can't box are skipped, as are extensions that would clash with the mocked type's
/// own members (see <see cref="Emit"/>).
/// </para>
/// <para>
/// The setup members are C# 14 extension members, like the mocked type's own, in the same namespace. C# then picks
/// between them as it does between a real object's members and extension methods, but for one case: a property access
/// is ambiguous when an extension method of the same name also applies (<c>ICollection&lt;int&gt;.Count</c> and
/// <c>Enumerable.Count()</c>), so such extension methods are left out.
/// </para>
/// </remarks>
internal static class ExtensionMembersEmitter
{
    public const string AttributeName = "Doppelganger.MockExtensionsAttribute";

    private static readonly SymbolDisplayFormat _format = MembersEmitter.Format;

    /// <summary>
    /// The extension classes declared with the attribute in the compilation's assembly.
    /// </summary>
    public static ImmutableArray<INamedTypeSymbol> GetExtensionClasses(Compilation compilation)
        => [.. compilation.Assembly.GetAttributes()
            .Where(static a => a.AttributeClass?.ToDisplayString() == AttributeName && a.ConstructorArguments.Length == 1)
            .Select(static a => a.ConstructorArguments[0].Value)
            .OfType<INamedTypeSymbol>()
            .Where(c => c.IsStatic && compilation.IsSymbolAccessibleWithin(c, compilation.Assembly))
            .Distinct<INamedTypeSymbol>(SymbolEqualityComparer.Default)];

    /// <summary>
    /// The setup members for the extensions that apply to <paramref name="mocked"/>, one source per receiver type, and the
    /// registration of the extensions named in lambdas, as <paramref name="named"/> gives them: the mocked type of the
    /// lambda's receiver and the member name.
    /// </summary>
    /// <remarks>
    /// A receiver's members are shared by every mocked type that converts to it, so an extension method is left out when
    /// any of them has a property of its name (<c>Count</c> for <c>Count()</c>), and an extension property when any of
    /// them has a method of its name: either would make the other ambiguous.
    /// </remarks>
    public static Sources Emit(IEnumerable<INamedTypeSymbol> mocked, IEnumerable<(INamedTypeSymbol Mocked, string Name)> named, Compilation compilation)
    {
        var classes = GetExtensionClasses(compilation);
        if (classes.IsEmpty)
        {
            return new(default, null);
        }

        var byReceiver = new Dictionary<INamedTypeSymbol, List<Extension>>(SymbolEqualityComparer.Default);
        List<Extension> For(INamedTypeSymbol receiver)
        {
            if (!byReceiver.TryGetValue(receiver, out var extensions))
            {
                extensions = GetExtensions(receiver, classes, compilation);
                byReceiver.Add(receiver, extensions);
            }

            return extensions;
        }

        var dropped = new HashSet<Extension>();
        foreach (var type in mocked.Where(static t => !ContainsTypeParameter(t)).Distinct<INamedTypeSymbol>(SymbolEqualityComparer.Default))
        {
            var extensions = GetReceivers(type, compilation).SelectMany(For).ToList();
            var properties = new HashSet<string>(GetOwnMembers(type).Where(static m => m is IPropertySymbol { IsIndexer: false } or IEventSymbol or IFieldSymbol).Select(static m => m.Name).Concat(extensions.Where(static e => e.IsProperty).Select(static e => e.Name)), StringComparer.Ordinal);
            var methods = new HashSet<string>(GetOwnMembers(type).Where(static m => m is IMethodSymbol { MethodKind: MethodKind.Ordinary }).Select(static m => m.Name), StringComparer.Ordinal);
            foreach (var extension in extensions)
            {
                if (extension.IsProperty ? methods.Contains(extension.Name) : properties.Contains(extension.Name))
                {
                    dropped.Add(extension);
                }
            }
        }

        var sources = new List<SourceModel>();
        foreach (var pair in byReceiver.OrderBy(static p => p.Key.ToDisplayString(_format), StringComparer.Ordinal))
        {
            var members = pair.Value.Where(e => !dropped.Contains(e)).ToList();
            if (members.Count > 0)
            {
                sources.Add(GetReceiverSource(pair.Key, members));
            }
        }

        // The extensions a lambda names, for any receiver its mocked type converts to
        var registered = named
            .Where(static n => !ContainsTypeParameter(n.Mocked))
            .SelectMany(n => GetReceivers(n.Mocked, compilation).SelectMany(r => For(r).Where(e => e.Name == n.Name && !dropped.Contains(e))))
            .Distinct()
            .ToList();
        return new(
            new([.. sources]),
            registered.Count > 0 ? new GeneratedSource("DoppelgangerExtensionMocks.g.cs", EmitRegistration(registered)) : null);
    }

    // The source of the setup members for the extensions of one receiver type, to be rendered
    private static SourceModel GetReceiverSource(INamedTypeSymbol receiver, List<Extension> extensions)
    {
        var receiverType = receiver.ToDisplayString(_format);
        var name = MembersEmitter.GetClassName(receiver);
        var className = name.Substring(0, name.Length - "MockMembers".Length) + "MockExtensions";
        var members = new EquatableList<ExtensionMemberModel>(extensions.Select(e =>
        {
            var parameters = Parameters(e);
            var types = parameters.Select(static p => p.Type.ToDisplayString(_format)).ToList();
            var method = e.Implementation;
            var (kind, result) = MembersEmitter.GetResult(method.ReturnType, method.ReturnsVoid);
            var returnType = method.ReturnType.ToDisplayString(_format);
            var action = types.Count == 0 ? "global::System.Action" : $"global::System.Action<{string.Join(", ", types)}>";
            var exception = $"global::System.Func<{string.Join(", ", types.Append("global::System.Exception"))}>";
            var callback = result is null ? $"{action}, {exception}" : $"global::System.Func<{string.Join(", ", types.Append(result))}>, {action}, {exception}";
            var delegateTypes = string.Join(", ", types.Prepend(receiverType).Concat(method.ReturnsVoid ? [] : [returnType]));
            return new ExtensionMemberModel(
                e.IsProperty ? "property" : "method",
                MembersEmitter.Escape(e.Name),
                $"{e.Class.Name}.{e.Name}",
                MembersEmitter.GetParameters(parameters, skipped: 1),
                result,
                callback,
                kind,
                returnType,
                method.ReturnsVoid ? $"global::System.Action<{delegateTypes}>" : $"global::System.Func<{delegateTypes}>",
                $"{e.Class.ToDisplayString(SymbolDisplayFormat.FullyQualifiedFormat)}.{MembersEmitter.Escape(method.Name)}",
                MembersEmitter.IsOblivious(method.Parameters, method.ReturnsVoid ? null : method.ReturnType));
        }));

        var model = new ExtensionMembersModel(
            className,
            MembersEmitter.EscapeXml(receiver.OriginalDefinition.ToDisplayString()),
            receiver.IsGenericType ? $" as <c>{MembersEmitter.EscapeXml(receiver.ToDisplayString())}</c>" : string.Empty,
            receiverType,
            members);
        return new SourceModel($"{className}.g.cs", "ExtensionMembers", model);
    }

    // A module initializer that registers each named extension, as a delegate to it, by receiver type
    private static string EmitRegistration(IEnumerable<Extension> extensions)
    {
        var text = new StringBuilder()
            .AppendLine("// <auto-generated/>")
            .AppendLine("#pragma warning disable")
            .AppendLine("#nullable enable")
            .AppendLine()
            .AppendLine("namespace Doppelganger")
            .AppendLine("{")
            .AppendLine("    /// <summary>Tells mocks which extension methods the Setup and Verify lambdas of this assembly name.</summary>")
            .AppendLine("    file static class ExtensionMockRegistration")
            .AppendLine("    {")
            .AppendLine("        [global::System.Runtime.CompilerServices.ModuleInitializer]")
            .AppendLine("        internal static void Register()")
            .AppendLine("        {");

        foreach (var group in extensions.GroupBy(static e => e.Receiver.ToDisplayString(SymbolDisplayFormat.FullyQualifiedFormat)).OrderBy(static g => g.Key, StringComparer.Ordinal))
        {
            var delegates = group
                .Select(e =>
                {
                    var method = e.Implementation;
                    var types = string.Join(", ", method.Parameters.Select(static p => p.Type.ToDisplayString(_format)).Concat(method.ReturnsVoid ? [] : [method.ReturnType.ToDisplayString(_format)]));
                    return $"new global::System.{(method.ReturnsVoid ? "Action" : "Func")}<{types}>({e.Class.ToDisplayString(SymbolDisplayFormat.FullyQualifiedFormat)}.{MembersEmitter.Escape(method.Name)})";
                })
                .Distinct()
                .OrderBy(static d => d, StringComparer.Ordinal);
            text.AppendLine($"            global::Doppelganger.Generated.ExtensionMockSupport.Register(typeof({group.Key}), {string.Join(", ", delegates)});");
        }

        return text.AppendLine("        }").AppendLine("    }").AppendLine("}").ToString();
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

    // The members a mocked type's setup members come from: its own, its interfaces' and its base types'
    private static IEnumerable<ISymbol> GetOwnMembers(INamedTypeSymbol type)
    {
        var types = new List<INamedTypeSymbol> { type };
        types.AddRange(type.AllInterfaces);
        for (var current = type.BaseType; current is not null; current = current.BaseType)
        {
            types.Add(current);
        }

        return types.SelectMany(static t => t.GetMembers()).Where(static m => !m.IsStatic);
    }

    /// <summary>
    /// The extensions of <paramref name="classes"/> whose receiver unifies with <paramref name="receiver"/>, constructed
    /// with the type arguments that gives. Of extensions with the same name and parameters, the one with the fewest type
    /// parameters is kept, as C# prefers it; one with the signature of a member of the receiver itself is left out.
    /// </summary>
    private static List<Extension> GetExtensions(INamedTypeSymbol receiver, ImmutableArray<INamedTypeSymbol> classes, Compilation compilation)
    {
        var found = new List<Extension>();
        foreach (var @class in classes)
        {
            // The methods that implement extension block members, which metadata may also show as classic extension methods
            var implementations = new HashSet<IMethodSymbol>(SymbolEqualityComparer.Default);
            foreach (var block in @class.GetTypeMembers().Where(static t => t.IsExtension))
            {
                foreach (var member in block.GetMembers())
                {
                    if (GetImplementation(member) is { } implementation)
                    {
                        implementations.Add(implementation.OriginalDefinition);
                    }
                }

                // A block without a receiver parameter, or with a by-reference one, only has static members, or ones on a value type
                if (block.ExtensionParameter is not { RefKind: RefKind.None } parameter
                    || Unify(parameter.Type, receiver, block.TypeParameters) is not { } typeArguments)
                {
                    continue;
                }

                foreach (var member in block.GetMembers())
                {
                    if (member.IsStatic || member is IMethodSymbol { MethodKind: not MethodKind.Ordinary } or IMethodSymbol { IsGenericMethod: true } or IPropertySymbol { IsIndexer: true }
                        || GetImplementation(member) is not { } implementation)
                    {
                        continue;
                    }

                    // The implementation is reported as constructed with the block's own type parameters
                    var definition = implementation.OriginalDefinition;
                    if (definition.TypeParameters.Length != typeArguments.Length)
                    {
                        continue;
                    }

                    var constructed = typeArguments.IsEmpty ? definition : definition.Construct([.. typeArguments]);
                    found.Add(new Extension(receiver, @class, member.Name, constructed, member is IPropertySymbol, block.TypeParameters.Length));
                }
            }

            foreach (var method in @class.GetMembers().OfType<IMethodSymbol>())
            {
                if (!method.IsExtensionMethod || method.MethodKind != MethodKind.Ordinary || implementations.Contains(method)
                    || method.Parameters[0].RefKind != RefKind.None
                    || Unify(method.Parameters[0].Type, receiver, method.TypeParameters) is not { } typeArguments)
                {
                    continue;
                }

                found.Add(new Extension(receiver, @class, method.Name, typeArguments.IsEmpty ? method : method.Construct([.. typeArguments]), false, method.TypeParameters.Length));
            }
        }

        var own = new List<ISymbol>(receiver.GetMembers());
        own.AddRange(receiver.AllInterfaces.SelectMany(static i => i.GetMembers()));
        return [.. found
            .Where(e => IsSupported(e, compilation) && !own.Any(m => !m.IsStatic && m.Name == e.Name && (e.IsProperty ? m is IPropertySymbol : m is IMethodSymbol method && SameParameters(method.Parameters, Parameters(e)))))
            .GroupBy(static e => (e.IsProperty, e.Name, Signature: string.Join(",", Parameters(e).Select(static p => p.Type.ToDisplayString()))))
            .Select(static g => g.OrderBy(static e => e.TypeParameterCount).First())];
    }

    // The static method that implements an extension block's method or property getter, as compiled
    private static IMethodSymbol? GetImplementation(ISymbol member) => member switch
    {
        IMethodSymbol { MethodKind: MethodKind.Ordinary } method => method.AssociatedExtensionImplementation,
        IPropertySymbol { GetMethod: { } getter } => getter.AssociatedExtensionImplementation,
        _ => null,
    };

    // The parameters after the receiver
    private static ImmutableArray<IParameterSymbol> Parameters(Extension extension) => extension.Implementation.Parameters.RemoveAt(0);

    private static bool SameParameters(ImmutableArray<IParameterSymbol> x, ImmutableArray<IParameterSymbol> y)
        => x.Length == y.Length && x.Zip(y, static (a, b) => SymbolEqualityComparer.Default.Equals(a.Type, b.Type) && a.RefKind == b.RefKind).All(static same => same);

    // Accessible, callable, satisfying its constraints, with a signature the mock can box, and few enough parameters for
    // a Func with the receiver
    private static bool IsSupported(Extension extension, Compilation compilation)
    {
        var method = extension.Implementation;
        var parameters = Parameters(extension);
        return compilation.IsSymbolAccessibleWithin(method, compilation.Assembly)
            && !IsObsoleteError(method.OriginalDefinition)
            && parameters.Length < 16
            && parameters.All(static p => p.RefKind == RefKind.None)
            && SourceGeneration.Signatures.IsSupported(method.ReturnType, method.ReturnsByRef || method.ReturnsByRefReadonly, parameters)
            && SatisfiesConstraints(method, compilation);
    }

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
                || parameter.ConstraintTypes.Any(c => !compilation.HasImplicitConversion(argument, Substitute(c, map, compilation))))
            {
                return false;
            }
        }

        return true;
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
    /// in the pattern. A receiver that is a type parameter itself never unifies: the mock can't tell its calls apart.
    /// </summary>
    private static ImmutableArray<ITypeSymbol>? Unify(ITypeSymbol pattern, INamedTypeSymbol receiver, ImmutableArray<ITypeParameterSymbol> typeParameters)
    {
        if (pattern is ITypeParameterSymbol || pattern.IsValueType)
        {
            return null;
        }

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

    // A call to a member marked [Obsolete(..., true)] doesn't compile, even with warnings off
    private static bool IsObsoleteError(ISymbol member)
        => member.GetAttributes().Any(static a => a.AttributeClass?.ToDisplayString() == "System.ObsoleteAttribute"
            && a.ConstructorArguments.Length == 2 && a.ConstructorArguments[1].Value is true);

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
    private sealed record Extension(INamedTypeSymbol Receiver, INamedTypeSymbol Class, string Name, IMethodSymbol Implementation, bool IsProperty, int TypeParameterCount);

    /// <summary>
    /// The sources <see cref="Emit"/> gives: the setup members for each receiver type, to be rendered, and the
    /// registration, if any extension is named.
    /// </summary>
    internal sealed record Sources(EquatableArray<SourceModel> Receivers, GeneratedSource? Registration);
}
