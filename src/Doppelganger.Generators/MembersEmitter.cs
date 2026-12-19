using System.Collections.Immutable;
using System.Globalization;
using System.Text;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;

namespace Doppelganger.Generators;

// One interface's members as C# 14 extension members on IMockedMembers<TInterface>. Works out what goes into
// Templates/Members.scriban.
internal static class MembersEmitter
{
    private static readonly SymbolDisplayFormat _format = SymbolDisplayFormat.FullyQualifiedFormat
        .AddMiscellaneousOptions(SymbolDisplayMiscellaneousOptions.IncludeNullableReferenceTypeModifier);

    // Fully qualified, with nullable annotations
    internal static SymbolDisplayFormat Format => _format;

    // Includes type arguments when a generic interface is generated as constructed
    private static readonly SymbolDisplayFormat _nameFormat = SymbolDisplayFormat.FullyQualifiedFormat
        .WithGlobalNamespaceStyle(SymbolDisplayGlobalNamespaceStyle.Omitted)
        .WithGenericsOptions(SymbolDisplayGenericsOptions.None);

    private static readonly SymbolCache<ImmutableArray<(ISymbol Member, string Suffix)>> _supportedMembers = new();

    // A generic extension block for a definition, or one for exactly the given construction, e.g. IRepository<Customer,
    // int>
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

        // With isolation, class mocks are created with new Mock<T>() without running a constructor, so no New members
        var constructors = @interface.TypeKind != TypeKind.Class || SourceGeneration.Isolation.IsEnabled(compilation)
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

    // Interceptors declare the same type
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
                var callback = GetCallback([], GetClassName(@interface), GetTypeParameters(@interface), supportedMethod, suffix, result);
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

    // Suffix tells apart the callback delegates of overloads. Cached since intercepted calls look them up many times.
    private static ImmutableArray<(ISymbol Member, string Suffix)> GetSupportedMembers(INamedTypeSymbol @interface, Compilation compilation)
        => _supportedMembers.Get(@interface, compilation, static (t, c) => [.. FindSupportedMembers(t, c)]);

    private static IEnumerable<(ISymbol Member, string Suffix)> FindSupportedMembers(INamedTypeSymbol @interface, Compilation compilation)
    {
        var within = compilation.Assembly;

        if (@interface is { TypeKind: TypeKind.Delegate, DelegateInvokeMethod: { } invoke })
        {
            if (IsSupported(invoke.ReturnType, invoke.ReturnsByRef || invoke.ReturnsByRefReadonly, invoke.Parameters))
            {
                yield return (invoke, string.Empty);
            }

            yield break;
        }

        // Base class members included, since overriding is decided per class. With isolation, hooked members too.
        List<ISymbol> candidates = @interface.TypeKind == TypeKind.Class
            ? [.. SourceGeneration.ClassMembers.Get(@interface, within, SourceGeneration.Isolation.IsEnabled(compilation)).Where(static m => m.Kind is SourceGeneration.ClassMemberKind.Mockable or SourceGeneration.ClassMemberKind.Hooked).Select(static m => m.Member)]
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
            GetCallback(callbacks, GetClassName(@interface), interfaceTypeParameters, method, suffix, result),
            kind,
            IsOblivious(method.Parameters, method.ReturnsVoid ? null : method.ReturnType));
    }

    private static PropertyModel GetProperty(string kind, IPropertySymbol property, INamedTypeSymbol type, IAssemblySymbol within)
    {
        var (canGet, canSet) = GetAccessors(property, type, within);
        return new(kind, Escape(property.Name), $"{property.ContainingType.Name}.{(property.IsIndexer ? "this[]" : property.Name)}", property.Type.ToDisplayString(_format), canGet, canSet, GetParameters(property.Parameters), IsOblivious(property.Parameters, property.Type));
    }

    // Init accessors aren't set up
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

    // The call binds to the declared member, the setup member to the override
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

    // Returns, Callback and ThrowsUsing delegates (only the last two for void). Func/Action when possible, otherwise a
    // generated delegate, nested in container.
    internal static string GetCallback(List<CallbackModel> callbacks, string container, ImmutableArray<ITypeParameterSymbol> interfaceTypeParameters, IMethodSymbol method, string suffix, string? result)
        => GetCallback(callbacks, container, [.. interfaceTypeParameters, .. method.TypeParameters], method.Name, suffix, method.Parameters, 0, result, IsOblivious(method.Parameters, method.ReturnsVoid ? null : method.ReturnType));

    // parameters are those the delegates take, after skipped leading ones, e.g. an extension's receiver
    internal static string GetCallback(List<CallbackModel> callbacks, string container, IReadOnlyList<ITypeParameterSymbol> typeParameters, string methodName, string suffix, ImmutableArray<IParameterSymbol> parameters, int skipped, string? result, bool oblivious)
    {
        var types = parameters.Select(static p => p.Type.ToDisplayString(_format)).ToList();
        if (!HasByReference(parameters) && types.Count < 16)
        {
            var action = types.Count == 0 ? "global::System.Action" : $"global::System.Action<{string.Join(", ", types)}>";
            var exception = $"global::System.Func<{string.Join(", ", types.Append("global::System.Exception"))}>";
            return result is null ? $"{action}, {exception}" : $"global::System.Func<{string.Join(", ", types.Append(result))}>, {action}, {exception}";
        }

        string Add(string kind, string returns)
            => AddDelegate(callbacks, container, typeParameters, methodName, $"{methodName}{suffix}{kind}", parameters, skipped, returns, oblivious);

        return result is null
            ? $"{Add("Callback", "void")}, {Add("Exception", "global::System.Exception")}"
            : $"{Add("Callback", result)}, {Add("Action", "void")}, {Add("Exception", "global::System.Exception")}";
    }

    // A delegate nested in container; returns its name there
    internal static string AddDelegate(List<CallbackModel> callbacks, string container, IReadOnlyList<ITypeParameterSymbol> typeParameters, string methodName, string name, ImmutableArray<IParameterSymbol> parameters, int skipped, string returns, bool oblivious)
    {
        callbacks.Add(new CallbackModel(EscapeXml(methodName), returns, name, FormatTypeParameters(typeParameters), GetParameters(parameters, skipped), FormatConstraints(typeParameters), oblivious));
        return $"{container}.{name}{FormatTypeParameters(typeParameters)}";
    }

    internal static bool HasByReference(ImmutableArray<IParameterSymbol> parameters) => parameters.Any(static p => p.RefKind != RefKind.None);

    // out arguments by reference so Out can find them; params elements one by one. skipped counts leading parameters
    // left out, e.g. an extension's receiver.
    internal static EquatableList<ParameterModel> GetParameters(ImmutableArray<IParameterSymbol> parameters, int skipped = 0)
    {
        var defaults = SourceGeneration.Parameters.GetDefaults(parameters);
        return new(parameters.Select(p =>
        {
            var ordinal = p.Ordinal - skipped;
            var type = p.Type.ToDisplayString(_format);
            var name = Escape(p.Name);

            // dynamic would make the whole call dynamically bound
            var slot = p switch
            {
                { RefKind: RefKind.Out } => $"global::Doppelganger.Generated.Slot.Out<{type}>(ref {name})",
                { Type: IDynamicTypeSymbol } => $"global::Doppelganger.Generated.Slot.Value<object>((object){name})",
                { IsParams: true } when GetElementType(p.Type) is { } element => $"global::Doppelganger.Generated.Slot.Params<{type}, {element.ToDisplayString(_format)}>({name})",
                _ => $"global::Doppelganger.Generated.Slot.Value<{type}>({name})",
            };

            var declaration = $"{(p.IsParams ? "params " : string.Empty)}{FormatRefKind(p.RefKind)}{type} {name}{(defaults[ordinal] is { } value ? " = " + value : string.Empty)}";
            return new ParameterModel(type, p.Type is IDynamicTypeSymbol ? "object" : type, name, GetPass(p.RefKind), ordinal, FormatRefKind(p.RefKind), declaration, slot);
        }));
    }

    // Array or params collection such as IEnumerable<T> or List<T>
    private static ITypeSymbol? GetElementType(ITypeSymbol type) => type switch
    {
        IArrayTypeSymbol array => array.ElementType,
        INamedTypeSymbol { IsGenericType: true, ConstructedFrom.SpecialType: SpecialType.System_Collections_Generic_IEnumerable_T } enumerable => enumerable.TypeArguments[0],
        _ => type.AllInterfaces.FirstOrDefault(static i => i.ConstructedFrom.SpecialType == SpecialType.System_Collections_Generic_IEnumerable_T)?.TypeArguments[0],
    };

    // Generated in an oblivious context too, so their types take null like the originals
    internal static bool IsOblivious(ImmutableArray<IParameterSymbol> parameters, ITypeSymbol? type)
        => parameters.Any(static p => SourceGeneration.Parameters.IsOblivious(p.Type)) || (type is not null && SourceGeneration.Parameters.IsOblivious(type));

    // ref readonly is passed like in
    private static string GetPass(RefKind refKind) => refKind switch
    {
        RefKind.Out => "out",
        RefKind.Ref => "ref",
        RefKind.In or RefKind.RefReadOnlyParameter => "in",
        _ => "value",
    };

    internal static string FormatTypeParameters(IEnumerable<ITypeParameterSymbol> typeParameters)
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

    // Simulacra can't generate these, so the mock never sees the calls
    private static bool IsSupported(ITypeSymbol type, bool returnsByRef, IEnumerable<IParameterSymbol> parameters)
        => SourceGeneration.Signatures.IsSupported(type, returnsByRef, parameters);

    internal static string FormatRefKind(RefKind refKind) => refKind switch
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

    // Tests_IRepository_1MockMembers, or Tests_IRepository_1_Tests_CustomerMockMembers for a construction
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
