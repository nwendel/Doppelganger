using System.Collections.Immutable;
using System.Globalization;
using System.Text;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;

namespace Doppelganger.Generators;

/// <summary>
/// Emits the members of one interface as C# 14 extension members on <c>IMockedMembers&lt;TInterface&gt;</c>. Every
/// parameter becomes an <c>Arg&lt;T&gt;</c>, and every setup takes a delegate with the member's exact signature.
/// The text is in <c>Templates/Members.scriban</c>; this class works out what goes into it.
/// </summary>
internal static class MembersEmitter
{
    private static readonly SymbolDisplayFormat _format = SymbolDisplayFormat.FullyQualifiedFormat
        .AddMiscellaneousOptions(SymbolDisplayMiscellaneousOptions.IncludeNullableReferenceTypeModifier);

    /// <summary>
    /// How generated code writes types: fully qualified, with nullable annotations.
    /// </summary>
    internal static SymbolDisplayFormat Format => _format;

    // Names of generated classes, which include type arguments when a generic interface is generated as constructed
    private static readonly SymbolDisplayFormat _nameFormat = SymbolDisplayFormat.FullyQualifiedFormat
        .WithGlobalNamespaceStyle(SymbolDisplayGlobalNamespaceStyle.Omitted)
        .WithGenericsOptions(SymbolDisplayGenericsOptions.None);

    // The members of a type that get a setup member; see GetSupportedMembers
    private static readonly SymbolCache<ImmutableArray<(ISymbol Member, string Suffix)>> _supportedMembers = new();

    /// <summary>
    /// The source with the members of <paramref name="interface"/>, to be rendered: a generic extension block for a
    /// generic interface definition, or one for exactly the given construction, such as
    /// <c>IRepository&lt;Customer, int&gt;</c>.
    /// </summary>
    public static SourceModel GetSource(INamedTypeSymbol @interface, Compilation compilation)
    {
        var within = compilation.Assembly;
        var className = GetClassName(@interface);
        var interfaceTypeParameters = GetTypeParameters(@interface);
        var members = new EquatableList<object>();
        var callbacks = new EquatableList<CallbackModel>();
        foreach (var (member, suffix) in GetSupportedMembers(@interface, compilation))
        {
            members.Add(member switch
            {
                IMethodSymbol method => GetMethod(callbacks, @interface, interfaceTypeParameters, method, suffix),
                IPropertySymbol { IsIndexer: true } indexer => GetProperty("indexer", indexer, @interface, within),
                _ => (object)GetProperty("property", (IPropertySymbol)member, @interface, within),
            });
        }

        // A class gets a New member for each constructor its simulacrum can call. With the isolation package it gets none:
        // a class mock is created with new Mock<T>(), like any other, without running a constructor
        var constructors = @interface.TypeKind != TypeKind.Class || SourceGeneration.Isolation.IsReferenced(compilation)
            ? []
            : new EquatableList<ConstructorModel>(SourceGeneration.Constructors.GetCallable(@interface, within)
                .Select(static c => new ConstructorModel(
                    SymbolDisplay.FormatLiteral(SourceGeneration.Constructors.GetId(c), quote: true),
                    GetParameters(c.Parameters),
                    string.Join(", ", c.Parameters.Select(static p => Escape(p.Name))),
                    IsOblivious(c.Parameters, null))));

        var model = new MembersModel(
            className,
            EscapeXml(@interface.OriginalDefinition.ToDisplayString()),
            GetTypeParameters(@interface).IsEmpty && @interface.IsGenericType ? $" as <c>{EscapeXml(@interface.ToDisplayString())}</c>" : string.Empty,
            FormatTypeParameters(interfaceTypeParameters),
            @interface.ToDisplayString(_format),
            FormatConstraints(interfaceTypeParameters),
            members,
            callbacks,
            constructors);

        return new SourceModel($"{className}.g.cs", "Members", model);
    }

    /// <summary>
    /// The type a generated setup member of <paramref name="interface"/> returns for <paramref name="member"/>, a method
    /// or an indexer, or null when it gets none. Interceptors of setup member calls declare the same type.
    /// </summary>
    internal static string? GetSetupType(INamedTypeSymbol @interface, ISymbol member, Compilation compilation)
    {
        var within = compilation.Assembly;
        var definition = member is IMethodSymbol method ? method.ConstructedFrom : member;
        foreach (var (supported, suffix) in GetSupportedMembers(@interface, compilation))
        {
            if (!IsSameOrOverride(supported, definition))
            {
                continue;
            }

            if (supported is IMethodSymbol supportedMethod)
            {
                var (_, result) = GetResult(supportedMethod.ReturnType, supportedMethod.ReturnsVoid);
                var callback = GetCallback([], @interface, GetTypeParameters(@interface), supportedMethod, suffix, result);
                return result is null ? $"global::Doppelganger.IVoidSetup<{callback}>" : $"global::Doppelganger.ISetup<{result}, {callback}>";
            }

            var indexer = (IPropertySymbol)supported;
            var type = indexer.Type.ToDisplayString(_format);
            var keys = string.Concat(indexer.Parameters.Select(static p => p.Type.ToDisplayString(_format) + ", "));
            var get = $"global::System.Func<{keys}{type}>, global::System.Action<{keys.Substring(0, keys.Length - 2)}>, global::System.Func<{keys}global::System.Exception>";
            var set = $"global::System.Action<{keys}{type}>, global::System.Func<{keys}{type}, global::System.Exception>";
            return GetAccessors(indexer, @interface, within) switch
            {
                (true, true) => $"global::Doppelganger.IIndexerSetup<{type}, {get}, {set}>",
                (true, false) => $"global::Doppelganger.ISetup<{type}, {get}>",
                _ => $"global::Doppelganger.IIndexerSetter<{type}, {set}>",
            };
        }

        return null;
    }

    /// <summary>
    /// The members that get a setup member, with the suffix that tells apart the callback delegates of overloads.
    /// Worked out once per type, as the calls in Setup and Verify lambdas that are intercepted look them up many times over.
    /// </summary>
    private static ImmutableArray<(ISymbol Member, string Suffix)> GetSupportedMembers(INamedTypeSymbol @interface, Compilation compilation)
        => _supportedMembers.Get(@interface, compilation, static (t, c) => [.. FindSupportedMembers(t, c)]);

    private static IEnumerable<(ISymbol Member, string Suffix)> FindSupportedMembers(INamedTypeSymbol @interface, Compilation compilation)
    {
        var within = compilation.Assembly;

        // A delegate is mocked as its Invoke method
        if (@interface is { TypeKind: TypeKind.Delegate, DelegateInvokeMethod: { } invoke })
        {
            if (IsSupported(invoke.ReturnType, invoke.ReturnsByRef || invoke.ReturnsByRefReadonly, invoke.Parameters))
            {
                yield return (invoke, string.Empty);
            }

            yield break;
        }

        // A class has setup members for the members its simulacrum overrides that are mockable, those of base classes
        // included, as they are mocked through the class: overriding them is decided per class. With the isolation
        // package, the members the profiler hooks too
        List<ISymbol> candidates = @interface.TypeKind == TypeKind.Class
            ? [.. SourceGeneration.ClassMembers.Get(@interface, within, SourceGeneration.Isolation.IsReferenced(compilation)).Where(static m => m.Kind is SourceGeneration.ClassMemberKind.Mockable or SourceGeneration.ClassMemberKind.Hooked).Select(static m => m.Member)]
            : [.. @interface.GetMembers().Where(static m => !m.IsStatic && m.IsAbstract)];

        var overloaded = candidates.OfType<IMethodSymbol>().GroupBy(static m => m.Name).Where(static g => g.Count() > 1).Select(static g => g.Key).ToImmutableHashSet();
        var index = 0;
        foreach (var member in candidates)
        {
            if (member is IPropertySymbol candidate && GetAccessors(candidate, @interface, within) is (false, false))
            {
                continue;
            }

            switch (member)
            {
                case IMethodSymbol { MethodKind: MethodKind.Ordinary } method when IsSupported(method.ReturnType, method.ReturnsByRef || method.ReturnsByRefReadonly, method.Parameters):
                    yield return (method, overloaded.Contains(method.Name) ? (index++).ToString(CultureInfo.InvariantCulture) : string.Empty);
                    break;
                case IPropertySymbol { IsIndexer: false } property when IsSupported(property.Type, property.ReturnsByRef || property.ReturnsByRefReadonly, property.Parameters):
                    yield return (property, string.Empty);
                    break;
                case IPropertySymbol { IsIndexer: true } indexer when IsSupported(indexer.Type, indexer.ReturnsByRef || indexer.ReturnsByRefReadonly, indexer.Parameters)
                    && indexer.Parameters.All(static p => p.RefKind == RefKind.None):
                    yield return (indexer, string.Empty);
                    break;
            }
        }
    }

    private static MethodModel GetMethod(List<CallbackModel> callbacks, INamedTypeSymbol @interface, ImmutableArray<ITypeParameterSymbol> interfaceTypeParameters, IMethodSymbol method, string suffix)
    {
        var (kind, result) = GetResult(method.ReturnType, method.ReturnsVoid);
        return new MethodModel(
            Escape(method.Name),
            $"{@interface.Name}.{method.Name}",
            FormatTypeParameters(method.TypeParameters),
            GetParameters(method.Parameters),
            FormatConstraints(method.TypeParameters),
            result,
            GetCallback(callbacks, @interface, interfaceTypeParameters, method, suffix, result),
            kind,
            IsOblivious(method.Parameters, method.ReturnsVoid ? null : method.ReturnType));
    }

    private static PropertyModel GetProperty(string kind, IPropertySymbol property, INamedTypeSymbol type, IAssemblySymbol within)
    {
        var (canGet, canSet) = GetAccessors(property, type, within);
        return new(kind, Escape(property.Name), $"{property.ContainingType.Name}.{(property.IsIndexer ? "this[]" : property.Name)}", property.Type.ToDisplayString(_format), canGet, canSet, GetParameters(property.Parameters), IsOblivious(property.Parameters, property.Type));
    }

    /// <summary>
    /// Whether a property can be set up as a getter and as a setter: an interface's accessors, or the accessors a class's
    /// simulacrum overrides or hooks that the test can call. Init accessors are not set up.
    /// </summary>
    private static (bool CanGet, bool CanSet) GetAccessors(IPropertySymbol property, INamedTypeSymbol type, IAssemblySymbol within)
    {
        if (type.TypeKind != TypeKind.Class)
        {
            return (property.GetMethod is not null, property.SetMethod is { IsInitOnly: false });
        }

        return (
            SourceGeneration.ClassMembers.GetAccessor(property, getter: true, within) is { } getter && SourceGeneration.ClassMembers.IsMockable(getter, within),
            SourceGeneration.ClassMembers.GetAccessor(property, getter: false, within) is { IsInitOnly: false } setter && SourceGeneration.ClassMembers.IsMockable(setter, within));
    }

    // A call is bound to the member the class or a base class declares, and the setup member to the override that the
    // simulacrum overrides
    private static bool IsSameOrOverride(ISymbol supported, ISymbol definition)
    {
        for (ISymbol? current = supported; current is not null; current = current switch
        {
            IMethodSymbol method => method.OverriddenMethod,
            IPropertySymbol property => property.OverriddenProperty,
            _ => null,
        })
        {
            if (SymbolEqualityComparer.Default.Equals(current, definition))
            {
                return true;
            }
        }

        return false;
    }

    /// <summary>
    /// The delegates a setup takes, as type arguments of its setup type: for a method that returns a value, one that
    /// returns the result, one that returns nothing for <c>Callback</c> and one that returns an exception for
    /// <c>ThrowsUsing</c>; for a method that returns nothing, the last two. Each is a Func or Action when the parameters
    /// allow it, otherwise one generated for the member.
    /// </summary>
    internal static string GetCallback(List<CallbackModel> callbacks, INamedTypeSymbol @interface, ImmutableArray<ITypeParameterSymbol> interfaceTypeParameters, IMethodSymbol method, string suffix, string? result)
    {
        var types = method.Parameters.Select(static p => p.Type.ToDisplayString(_format)).ToList();
        if (method.Parameters.All(static p => p.RefKind == RefKind.None) && types.Count < 16)
        {
            var action = types.Count == 0 ? "global::System.Action" : $"global::System.Action<{string.Join(", ", types)}>";
            var exception = $"global::System.Func<{string.Join(", ", types.Append("global::System.Exception"))}>";
            return result is null ? $"{action}, {exception}" : $"global::System.Func<{string.Join(", ", types.Append(result))}>, {action}, {exception}";
        }

        var typeParameters = interfaceTypeParameters.Concat(method.TypeParameters).ToArray();
        var oblivious = IsOblivious(method.Parameters, method.ReturnsVoid ? null : method.ReturnType);
        string Add(string kind, string returns)
        {
            var name = $"{method.Name}{suffix}{kind}";
            callbacks.Add(new CallbackModel(EscapeXml(method.Name), returns, name, FormatTypeParameters(typeParameters), GetParameters(method.Parameters), FormatConstraints(typeParameters), oblivious));
            return $"{GetClassName(@interface)}.{name}{FormatTypeParameters(typeParameters)}";
        }

        return result is null
            ? $"{Add("Callback", "void")}, {Add("Exception", "global::System.Exception")}"
            : $"{Add("Callback", result)}, {Add("Action", "void")}, {Add("Exception", "global::System.Exception")}";
    }

    /// <summary>
    /// The parameters, declared as on the interface, with how the setup member hands each argument to
    /// <c>MockSupport</c>: an <c>out</c> argument by reference, to find the value <c>Out</c> gave it, and the
    /// elements of a params argument one by one. <paramref name="skipped"/> is the number of parameters left out before
    /// these, such as an extension method's receiver.
    /// </summary>
    internal static EquatableList<ParameterModel> GetParameters(ImmutableArray<IParameterSymbol> parameters, int skipped = 0)
    {
        var defaults = SourceGeneration.Parameters.GetDefaults(parameters);
        return new(parameters.Select(p =>
        {
            var ordinal = p.Ordinal - skipped;
            var type = p.Type.ToDisplayString(_format);
            var name = Escape(p.Name);

            // A dynamic argument would make the whole call dynamically bound, so it goes as an object
            var slot = p switch
            {
                { RefKind: RefKind.Out } => $"global::Doppelganger.Generated.Slot.Out<{type}>(ref {name})",
                { Type: IDynamicTypeSymbol } => $"global::Doppelganger.Generated.Slot.Value<object>((object){name})",
                { IsParams: true } when GetElementType(p.Type) is { } element => $"global::Doppelganger.Generated.Slot.Params<{type}, {element.ToDisplayString(_format)}>({name})",
                _ => $"global::Doppelganger.Generated.Slot.Value<{type}>({name})",
            };

            var declaration = $"{(p.IsParams ? "params " : string.Empty)}{FormatRefKind(p.RefKind)}{type} {name}{(defaults[ordinal] is { } value ? " = " + value : string.Empty)}";
            return new ParameterModel(type, name, GetPass(p.RefKind), ordinal, FormatRefKind(p.RefKind), declaration, slot);
        }));
    }

    // The element type of an array or of a params collection, such as IEnumerable<T> or List<T>
    private static ITypeSymbol? GetElementType(ITypeSymbol type) => type switch
    {
        IArrayTypeSymbol array => array.ElementType,
        INamedTypeSymbol { IsGenericType: true, ConstructedFrom.SpecialType: SpecialType.System_Collections_Generic_IEnumerable_T } enumerable => enumerable.TypeArguments[0],
        _ => type.AllInterfaces.FirstOrDefault(static i => i.ConstructedFrom.SpecialType == SpecialType.System_Collections_Generic_IEnumerable_T)?.TypeArguments[0],
    };

    // Members declared in a nullable-oblivious context are generated in one, so their types take null like the originals
    internal static bool IsOblivious(ImmutableArray<IParameterSymbol> parameters, ITypeSymbol? type)
        => parameters.Any(static p => SourceGeneration.Parameters.IsOblivious(p.Type)) || (type is not null && SourceGeneration.Parameters.IsOblivious(type));

    // How the recording call passes an argument; ref readonly is passed like in
    private static string GetPass(RefKind refKind) => refKind switch
    {
        RefKind.Out => "out",
        RefKind.Ref => "ref",
        RefKind.In or RefKind.RefReadOnlyParameter => "in",
        _ => "value",
    };

    private static string FormatTypeParameters(IEnumerable<ITypeParameterSymbol> typeParameters)
    {
        var names = string.Join(", ", typeParameters.Select(static t => t.Name));
        return names.Length == 0 ? string.Empty : $"<{names}>";
    }

    internal static (string Kind, string? Result) GetResult(ITypeSymbol type, bool returnsVoid)
    {
        if (returnsVoid)
        {
            return ("Value", null);
        }

        var definition = type.OriginalDefinition.ToDisplayString();
        return definition switch
        {
            "System.Threading.Tasks.Task" => ("Task", null),
            "System.Threading.Tasks.ValueTask" => ("ValueTask", null),
            "System.Threading.Tasks.Task<TResult>" => ("Task", ((INamedTypeSymbol)type).TypeArguments[0].ToDisplayString(_format)),
            "System.Threading.Tasks.ValueTask<TResult>" => ("ValueTask", ((INamedTypeSymbol)type).TypeArguments[0].ToDisplayString(_format)),
            _ => ("Value", type.ToDisplayString(_format)),
        };
    }

    // Simulacra cannot generate members with these, so the mock never sees their calls
    private static bool IsSupported(ITypeSymbol type, bool returnsByRef, IEnumerable<IParameterSymbol> parameters)
        => SourceGeneration.Signatures.IsSupported(type, returnsByRef, parameters);

    private static string FormatRefKind(RefKind refKind) => refKind switch
    {
        RefKind.Ref => "ref ",
        RefKind.Out => "out ",
        RefKind.In => "in ",
        RefKind.RefReadOnlyParameter => "ref readonly ",
        _ => string.Empty,
    };

    internal static string FormatConstraints(IEnumerable<ITypeParameterSymbol> typeParameters)
    {
        var builder = new StringBuilder();
        foreach (var typeParameter in typeParameters)
        {
            var constraints = new List<string>();
            if (typeParameter.HasReferenceTypeConstraint)
            {
                constraints.Add(typeParameter.ReferenceTypeConstraintNullableAnnotation == NullableAnnotation.Annotated ? "class?" : "class");
            }
            else if (typeParameter.HasUnmanagedTypeConstraint)
            {
                constraints.Add("unmanaged");
            }
            else if (typeParameter.HasValueTypeConstraint)
            {
                constraints.Add("struct");
            }
            else if (typeParameter.HasNotNullConstraint)
            {
                constraints.Add("notnull");
            }

            constraints.AddRange(typeParameter.ConstraintTypes.Select(static t => t.ToDisplayString(_format)));

            if (typeParameter.HasConstructorConstraint && !typeParameter.HasValueTypeConstraint)
            {
                constraints.Add("new()");
            }

            if (constraints.Count > 0)
            {
                builder.Append($" where {typeParameter.Name} : {string.Join(", ", constraints)}");
            }
        }

        return builder.ToString();
    }

    private static ImmutableArray<ITypeParameterSymbol> GetTypeParameters(INamedTypeSymbol @interface)
        => SymbolEqualityComparer.Default.Equals(@interface, @interface.OriginalDefinition) ? @interface.TypeParameters : [];

    // Tests_IRepository_1MockMembers for a definition, Tests_IRepository_1_Tests_CustomerMockMembers for a construction
    internal static string GetClassName(INamedTypeSymbol @interface)
    {
        var name = Sanitize(@interface.ToDisplayString(_nameFormat)) + (@interface.Arity > 0 ? "_" + @interface.Arity : string.Empty);
        var typeArguments = GetTypeParameters(@interface).IsEmpty ? GetAllTypeArguments(@interface).ToList() : [];
        return typeArguments.Count == 0
            ? $"{name}MockMembers"
            : $"{name}_{string.Join("_", typeArguments.Select(static t => Sanitize(t.ToDisplayString(_nameFormat))))}MockMembers";
    }

    private static IEnumerable<ITypeSymbol> GetAllTypeArguments(INamedTypeSymbol type)
        => (type.ContainingType is { } containing ? GetAllTypeArguments(containing) : []).Concat(type.TypeArguments);

    private static string Sanitize(string name) => new([.. name.Select(static c => char.IsLetterOrDigit(c) ? c : '_')]);

    internal static string Escape(string name) => SyntaxFacts.GetKeywordKind(name) != Microsoft.CodeAnalysis.CSharp.SyntaxKind.None ? "@" + name : name;

    internal static string EscapeXml(string text) => text.Replace("&", "&amp;").Replace("<", "&lt;").Replace(">", "&gt;");
}
