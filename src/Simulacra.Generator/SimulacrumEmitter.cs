using System.Collections.Immutable;
using System.Text;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;

namespace Simulacra.Generator;

/// <summary>
/// Writes the source of a simulacrum class for a set of interfaces. The text is in <c>Templates/Simulacrum.scriban</c>;
/// this class works out what goes into it.
/// </summary>
internal sealed class SimulacrumEmitter
{
    public const string ClassNamePlaceholder = "__SIMULACRUM_CLASS_NAME__";

    // Fully qualified, with nullable annotations, for member signatures
    private static readonly SymbolDisplayFormat _signatureFormat = SymbolDisplayFormat.FullyQualifiedFormat
        .AddMiscellaneousOptions(SymbolDisplayMiscellaneousOptions.IncludeNullableReferenceTypeModifier);

    // Fully qualified, without nullable reference annotations, for typeof expressions and runtime keys
    private static readonly SymbolDisplayFormat _typeOfFormat = SymbolDisplayFormat.FullyQualifiedFormat;

    // Nullability attributes change what an implementation may accept or return, so implementations repeat them
    private static readonly ImmutableHashSet<string> _nullabilityAttributes = ImmutableHashSet.Create(
        StringComparer.Ordinal,
        "AllowNullAttribute",
        "DisallowNullAttribute",
        "MaybeNullAttribute",
        "MaybeNullWhenAttribute",
        "NotNullAttribute",
        "NotNullIfNotNullAttribute",
        "NotNullWhenAttribute");

    private readonly Compilation _compilation;
    private readonly List<FieldModel> _fields = [];
    private readonly List<object> _members = [];
    private readonly List<string> _unsupported = [];
    private int _methodCount;

    private SimulacrumEmitter(Compilation compilation)
    {
        _compilation = compilation;
    }

    /// <summary>
    /// Returns the class source, or null and the reasons when a member of the set cannot be simulated.
    /// </summary>
    public static string? Emit(ImmutableArray<INamedTypeSymbol> interfaces, Compilation compilation, out IReadOnlyList<string> unsupported)
    {
        var emitter = new SimulacrumEmitter(compilation);
        if (interfaces is [{ TypeKind: TypeKind.Delegate, DelegateInvokeMethod: { } invoke } @delegate])
        {
            // A delegate is simulated by a public Invoke method, which the delegate is created from
            emitter.AddMethod(@delegate, invoke, isPublic: true);
            unsupported = emitter._unsupported;
            return emitter._unsupported.Count > 0 ? null : emitter.Build([]);
        }

        if (interfaces is [{ TypeKind: TypeKind.Class } @class])
        {
            // A class is simulated by deriving from it: its overridable members go through the pipeline
            emitter.AddClass(@class);
            unsupported = emitter._unsupported;
            return emitter._unsupported.Count > 0 ? null : emitter.BuildClass(@class);
        }

        foreach (var @interface in GetAllInterfaces(interfaces))
        {
            emitter.AddInterface(@interface);
        }

        unsupported = emitter._unsupported;
        return emitter._unsupported.Count > 0 ? null : emitter.Build(interfaces);
    }

    public static string GetTypeOf(ITypeSymbol type) => $"typeof({type.ToDisplayString(_typeOfFormat)})";

    public static string GetRuntimeName(ITypeSymbol type) => type.ToDisplayString(_typeOfFormat);

    private string Build(ImmutableArray<INamedTypeSymbol> interfaces)
    {
        var model = new SimulacrumClassModel(
            typeof(SimulacrumEmitter).Assembly.GetName().Version?.ToString() ?? string.Empty,
            ClassNamePlaceholder,
            string.Join(", ", interfaces.Select(static i => i.ToDisplayString(_signatureFormat))),
            _fields,
            _members,
            false,
            []);

        return Templates.Templates.Render("Simulacrum", model);
    }

    private string BuildClass(INamedTypeSymbol @class)
    {
        var constructors = SourceGeneration.Constructors.GetCallable(@class, _compilation.Assembly)
            .Select(static c => new ConstructorModel(
                SymbolDisplay.FormatLiteral(SourceGeneration.Constructors.GetId(c), quote: true),
                string.Join(", ", c.Parameters.Select(static p => $"{GetConstructorParameterType(p.Type)} {Escape(p.Name)}")),
                string.Join(", ", c.Parameters.Select(static p => (p.RefKind == RefKind.None ? string.Empty : "in ") + Escape(p.Name))),
                string.Join(", ", c.Parameters.Select(static p => $"({GetConstructorParameterType(p.Type)})constructor.Arguments[{p.Ordinal}]!"))))
            .ToList();

        var model = new SimulacrumClassModel(
            typeof(SimulacrumEmitter).Assembly.GetName().Version?.ToString() ?? string.Empty,
            ClassNamePlaceholder,
            @class.ToDisplayString(_signatureFormat),
            _fields,
            _members,
            true,
            constructors);

        return Templates.Templates.Render("Simulacrum", model);
    }

    // A dynamic argument would make the base constructor call dynamically bound, which a constructor initializer can't be
    private static string GetConstructorParameterType(ITypeSymbol type)
        => type is IDynamicTypeSymbol ? "object" : type.ToDisplayString(_signatureFormat);

    /// <summary>
    /// Adds an override for every member of the class and its base classes that <c>ClassMembers</c> says a proxy handles.
    /// </summary>
    private void AddClass(INamedTypeSymbol @class)
    {
        foreach (var (member, kind) in SourceGeneration.ClassMembers.Get(@class, _compilation.Assembly))
        {
            if (kind == SourceGeneration.ClassMemberKind.Inaccessible)
            {
                Unsupported(member, "it is abstract and not accessible from this assembly, so no class here can derive from its class");
                continue;
            }

            // An abstract member with a signature the pipeline can't handle is reported by CheckSignature
            switch (member)
            {
                case IMethodSymbol method:
                    AddOverride(method);
                    break;
                case IPropertySymbol property:
                    AddOverride(property);
                    break;
                case IEventSymbol @event:
                    AddOverride(@event);
                    break;
            }
        }
    }

    private void AddOverride(IMethodSymbol method)
    {
        if (!CheckSignature(method, method.ReturnType, method.ReturnsByRef || method.ReturnsByRefReadonly, method.Parameters))
        {
            return;
        }

        var field = AddClassMethodField(method);
        var methodInfo = method.TypeParameters.Length == 0
            ? field
            : $"{field}.MakeGenericMethod({string.Join(", ", method.TypeParameters.Select(static t => $"typeof({t.Name})"))})";

        var typeParameters = method.TypeParameters.Length == 0
            ? string.Empty
            : $"<{string.Join(", ", method.TypeParameters.Select(static t => t.Name))}>";

        _members.Add(new MethodMemberModel(
            FormatAttributes(method.GetReturnTypeAttributes(), "return: "),
            method.ReturnType.ToDisplayString(_signatureFormat),
            string.Empty,
            Escape(method.Name),
            typeParameters,
            FormatParameters(method.Parameters),
            FormatConstraints(method),
            GetInvocation(methodInfo, method.Parameters, method.ReturnsVoid ? null : method.ReturnType))
        {
            Modifiers = GetOverrideModifiers(method),
        });
    }

    private void AddOverride(IPropertySymbol property)
    {
        if (!CheckSignature(property, property.Type, property.ReturnsByRef || property.ReturnsByRefReadonly, property.Parameters))
        {
            return;
        }

        var accessors = new List<AccessorModel>();
        if (SourceGeneration.ClassMembers.GetAccessor(property, getter: true, _compilation.Assembly) is { } getter)
        {
            accessors.Add(new AccessorModel("get", GetInvocation(AddClassMethodField(getter), getter.Parameters, property.Type)) { Modifiers = GetAccessorModifiers(property, getter) });
        }

        if (SourceGeneration.ClassMembers.GetAccessor(property, getter: false, _compilation.Assembly) is { } setter)
        {
            accessors.Add(new AccessorModel(setter.IsInitOnly ? "init" : "set", GetInvocation(AddClassMethodField(setter), setter.Parameters, null)) { Modifiers = GetAccessorModifiers(property, setter) });
        }

        if (accessors.Count == 0)
        {
            return;
        }

        var name = property.IsIndexer
            ? $"this[{FormatParameters(property.Parameters)}]"
            : Escape(property.Name);

        _members.Add(new AccessorMemberModel("property", FormatAttributes(property.GetAttributes(), string.Empty), property.Type.ToDisplayString(_signatureFormat), string.Empty, name, accessors) { Modifiers = GetOverrideModifiers(property) });
    }

    private void AddOverride(IEventSymbol @event)
    {
        var accessors = new List<AccessorModel>();
        foreach (var (keyword, accessor) in new[] { ("add", @event.AddMethod), ("remove", @event.RemoveMethod) })
        {
            if (accessor is not null)
            {
                accessors.Add(new AccessorModel(keyword, GetInvocation(AddClassMethodField(accessor), accessor.Parameters, null)));
            }
        }

        _members.Add(new AccessorMemberModel("event", string.Empty, @event.Type.ToDisplayString(_signatureFormat), string.Empty, Escape(@event.Name), accessors) { Modifiers = GetOverrideModifiers(@event) });
    }

    private string GetOverrideModifiers(ISymbol member) => $"{FormatAccessibility(member)} override ";

    // An accessor with an accessibility of its own repeats it
    private string GetAccessorModifiers(IPropertySymbol property, IMethodSymbol accessor)
        => accessor.DeclaredAccessibility == property.DeclaredAccessibility ? string.Empty : FormatAccessibility(accessor) + " ";

    // Overriding a protected internal member of another assembly makes it protected
    private string FormatAccessibility(ISymbol member) => member.DeclaredAccessibility switch
    {
        Accessibility.Public => "public",
        Accessibility.Protected => "protected",
        Accessibility.ProtectedOrInternal => SymbolEqualityComparer.Default.Equals(member.ContainingAssembly, _compilation.Assembly) ? "protected internal" : "protected",
        Accessibility.ProtectedAndInternal => "private protected",
        _ => "internal",
    };

    private static IEnumerable<INamedTypeSymbol> GetAllInterfaces(ImmutableArray<INamedTypeSymbol> interfaces)
    {
        var seen = new HashSet<INamedTypeSymbol>(SymbolEqualityComparer.Default);
        foreach (var @interface in interfaces)
        {
            if (seen.Add(@interface))
            {
                yield return @interface;
            }

            foreach (var inherited in @interface.AllInterfaces)
            {
                if (seen.Add(inherited))
                {
                    yield return inherited;
                }
            }
        }
    }

    private void AddInterface(INamedTypeSymbol @interface)
    {
        foreach (var member in @interface.GetMembers())
        {
            // Members with a default implementation keep it; only abstract members go through the pipeline
            if (!member.IsAbstract)
            {
                continue;
            }

            // The compiler already rejects such an interface as a type argument (CS8920), so this only names the
            // members; a property or event is reported once, not again for each of its accessors
            if (member.IsStatic)
            {
                if (member is not IMethodSymbol { AssociatedSymbol: not null })
                {
                    Unsupported(member, "static abstract members are not supported");
                }

                continue;
            }

            switch (member)
            {
                case IMethodSymbol { MethodKind: MethodKind.Ordinary } method:
                    AddMethod(@interface, method);
                    break;
                case IPropertySymbol property:
                    AddProperty(@interface, property);
                    break;
                case IEventSymbol @event:
                    AddEvent(@interface, @event);
                    break;
            }
        }
    }

    private void AddMethod(INamedTypeSymbol @interface, IMethodSymbol method, bool isPublic = false)
    {
        if (!CheckSignature(method, method.ReturnType, method.ReturnsByRef || method.ReturnsByRefReadonly, method.Parameters))
        {
            return;
        }

        var field = AddMethodField(@interface, method);
        var methodInfo = method.TypeParameters.Length == 0
            ? field
            : $"{field}.MakeGenericMethod({string.Join(", ", method.TypeParameters.Select(static t => $"typeof({t.Name})"))})";

        var typeParameters = method.TypeParameters.Length == 0
            ? string.Empty
            : $"<{string.Join(", ", method.TypeParameters.Select(static t => t.Name))}>";

        _members.Add(new MethodMemberModel(
            FormatAttributes(method.GetReturnTypeAttributes(), "return: "),
            method.ReturnType.ToDisplayString(_signatureFormat),
            isPublic ? string.Empty : @interface.ToDisplayString(_signatureFormat),
            Escape(method.Name),
            typeParameters,
            FormatParameters(method.Parameters),
            FormatConstraints(method),
            GetInvocation(methodInfo, method.Parameters, method.ReturnsVoid ? null : method.ReturnType))
        {
            Modifiers = isPublic ? "public " : string.Empty,
        });
    }

    private void AddProperty(INamedTypeSymbol @interface, IPropertySymbol property)
    {
        if (!CheckSignature(property, property.Type, property.ReturnsByRef || property.ReturnsByRefReadonly, property.Parameters))
        {
            return;
        }

        var name = property.IsIndexer
            ? $"this[{FormatParameters(property.Parameters)}]"
            : Escape(property.Name);

        var accessors = new List<AccessorModel>();
        if (property.GetMethod is { } getter)
        {
            accessors.Add(new AccessorModel("get", GetInvocation(AddMethodField(@interface, getter), getter.Parameters, property.Type)));
        }

        if (property.SetMethod is { } setter)
        {
            accessors.Add(new AccessorModel(setter.IsInitOnly ? "init" : "set", GetInvocation(AddMethodField(@interface, setter), setter.Parameters, null)));
        }

        _members.Add(new AccessorMemberModel("property", FormatAttributes(property.GetAttributes(), string.Empty), property.Type.ToDisplayString(_signatureFormat), @interface.ToDisplayString(_signatureFormat), name, accessors));
    }

    private void AddEvent(INamedTypeSymbol @interface, IEventSymbol @event)
    {
        var accessors = new List<AccessorModel>();
        foreach (var (keyword, accessor) in new[] { ("add", @event.AddMethod), ("remove", @event.RemoveMethod) })
        {
            if (accessor is not null)
            {
                accessors.Add(new AccessorModel(keyword, GetInvocation(AddMethodField(@interface, accessor), accessor.Parameters, null)));
            }
        }

        _members.Add(new AccessorMemberModel("event", string.Empty, @event.Type.ToDisplayString(_signatureFormat), @interface.ToDisplayString(_signatureFormat), Escape(@event.Name), accessors));
    }

    private static InvocationModel GetInvocation(string methodInfo, ImmutableArray<IParameterSymbol> parameters, ITypeSymbol? returnType)
        => new(
            methodInfo,
            string.Join(", ", parameters.Select(static p => Escape(p.Name))),
            [.. parameters.Where(static p => p.RefKind == RefKind.Out).Select(static p => Escape(p.Name))],
            [.. parameters.Where(static p => p.RefKind is RefKind.Ref or RefKind.Out).Select(static p => new OutputModel(Escape(p.Name), p.Type.ToDisplayString(_signatureFormat), p.Ordinal))],
            returnType?.ToDisplayString(_signatureFormat));

    /// <summary>
    /// Adds a static field holding the reflected interface method, looked up once per simulacrum type.
    /// </summary>
    private string AddMethodField(INamedTypeSymbol @interface, IMethodSymbol method)
    {
        var name = $"__method{_methodCount++}";
        var parameterTypes = string.Join(", ", method.Parameters.Select(p => GetRuntimeType(p.Type) + (p.RefKind == RefKind.None ? string.Empty : ".MakeByRefType()")));
        _fields.Add(new FieldModel(name, GetTypeOf(@interface), method.MetadataName, method.TypeParameters.Length, parameterTypes));
        return name;
    }

    /// <summary>
    /// Adds a static field holding the reflected class method, looked up on the class that declares it.
    /// </summary>
    private string AddClassMethodField(IMethodSymbol method)
    {
        var name = AddMethodField(method.ContainingType, method);
        _fields[_fields.Count - 1] = _fields[_fields.Count - 1] with { Lookup = "GetDeclaredMethod" };
        return name;
    }

    /// <summary>
    /// An expression for the runtime type. Method type parameters cannot appear in a static field initializer,
    /// so types containing them are built with Type.MakeGenericMethodParameter.
    /// </summary>
    private static string GetRuntimeType(ITypeSymbol type)
    {
        if (!NeedsConstruction(type))
        {
            return GetTypeOf(type);
        }

        return type switch
        {
            ITypeParameterSymbol parameter => $"global::System.Type.MakeGenericMethodParameter({parameter.Ordinal})",
            IArrayTypeSymbol { Rank: 1, IsSZArray: true } array => $"{GetRuntimeType(array.ElementType)}.MakeArrayType()",
            IArrayTypeSymbol array => $"{GetRuntimeType(array.ElementType)}.MakeArrayType({array.Rank})",
            IDynamicTypeSymbol => "typeof(object)",
            INamedTypeSymbol named => $"typeof({named.ConstructUnboundGenericType().ToDisplayString(_typeOfFormat)}).MakeGenericType({string.Join(", ", GetAllTypeArguments(named).Select(GetRuntimeType))})",
            _ => GetTypeOf(type),
        };
    }

    private static bool NeedsConstruction(ITypeSymbol type) => type switch
    {
        ITypeParameterSymbol { TypeParameterKind: TypeParameterKind.Method } => true,
        IDynamicTypeSymbol => true,
        IArrayTypeSymbol array => NeedsConstruction(array.ElementType),
        INamedTypeSymbol { IsGenericType: true } named => GetAllTypeArguments(named).Any(NeedsConstruction),
        _ => false,
    };

    // Type arguments of containing types come first, matching the order the runtime expects
    private static IEnumerable<ITypeSymbol> GetAllTypeArguments(INamedTypeSymbol type)
        => (type.ContainingType is { } containing ? GetAllTypeArguments(containing) : []).Concat(type.TypeArguments);

    private bool CheckSignature(ISymbol member, ITypeSymbol returnType, bool returnsByRef, ImmutableArray<IParameterSymbol> parameters)
    {
        if (returnsByRef)
        {
            Unsupported(member, "ref returns are not supported");
            return false;
        }

        foreach (var type in parameters.Select(static p => p.Type).Append(returnType))
        {
            if (type.IsRefLikeType)
            {
                Unsupported(member, $"ref struct type '{type.ToDisplayString()}' cannot be boxed");
                return false;
            }

            if (type.TypeKind is TypeKind.Pointer or TypeKind.FunctionPointer)
            {
                Unsupported(member, "pointer types are not supported");
                return false;
            }
        }

        return true;
    }

    private void Unsupported(ISymbol member, string reason)
        => _unsupported.Add($"{member.ToDisplayString()}|{reason}");

    private string FormatParameters(ImmutableArray<IParameterSymbol> parameters)
    {
        var defaults = SourceGeneration.Parameters.GetDefaults(parameters);
        return string.Join(", ", parameters.Select(p =>
            $"{FormatAttributes(p.GetAttributes(), string.Empty)}{(p.IsParams ? "params " : string.Empty)}{FormatRefKind(p.RefKind)}"
            + $"{p.Type.ToDisplayString(_signatureFormat)} {Escape(p.Name)}{(defaults[p.Ordinal] is { } value ? " = " + value : string.Empty)}"));
    }

    /// <summary>
    /// The nullability attributes among <paramref name="attributes"/>, each followed by a space, such as
    /// <c>[global::System.Diagnostics.CodeAnalysis.NotNullWhenAttribute(true)] </c>.
    /// </summary>
    private string FormatAttributes(ImmutableArray<AttributeData> attributes, string target)
    {
        var text = new StringBuilder();
        foreach (var attribute in attributes)
        {
            if (attribute.AttributeClass is not { } type
                || !_nullabilityAttributes.Contains(type.Name)
                || type.ContainingNamespace.ToDisplayString() != "System.Diagnostics.CodeAnalysis"
                || !_compilation.IsSymbolAccessibleWithin(type, _compilation.Assembly))
            {
                continue;
            }

            var arguments = attribute.ConstructorArguments.Select(static a => a.ToCSharpString())
                .Concat(attribute.NamedArguments.Select(static a => $"{a.Key} = {a.Value.ToCSharpString()}"))
                .ToList();
            text.Append($"[{target}{type.ToDisplayString(_typeOfFormat)}{(arguments.Count == 0 ? string.Empty : $"({string.Join(", ", arguments)})")}] ");
        }

        return text.ToString();
    }

    private static string FormatRefKind(RefKind refKind) => refKind switch
    {
        RefKind.Ref => "ref ",
        RefKind.Out => "out ",
        RefKind.In => "in ",
        RefKind.RefReadOnlyParameter => "ref readonly ",
        _ => string.Empty,
    };

    /// <summary>
    /// Explicit implementations may only restate class, struct and default constraints; the rest, including whether the
    /// class constraint is nullable, are inherited. A type parameter constrained to a class type is restated as class, so
    /// T? means a nullable reference rather than Nullable&lt;T&gt;.
    /// </summary>
    private static string FormatConstraints(IMethodSymbol method)
    {
        var annotated = new HashSet<ITypeParameterSymbol>(SymbolEqualityComparer.Default);
        foreach (var type in method.Parameters.Select(static p => p.Type).Append(method.ReturnType))
        {
            CollectAnnotatedTypeParameters(type, annotated);
        }

        var clauses = new StringBuilder();
        foreach (var parameter in method.TypeParameters)
        {
            var constraint =
                parameter.HasValueTypeConstraint || parameter.HasUnmanagedTypeConstraint ? "struct" :
                parameter.HasReferenceTypeConstraint || parameter.IsReferenceType ? "class" :
                annotated.Contains(parameter) ? "default" :
                null;

            if (constraint is not null)
            {
                clauses.Append($" where {parameter.Name} : {constraint}");
            }
        }

        return clauses.ToString();
    }

    private static void CollectAnnotatedTypeParameters(ITypeSymbol type, HashSet<ITypeParameterSymbol> annotated)
    {
        switch (type)
        {
            case ITypeParameterSymbol { NullableAnnotation: NullableAnnotation.Annotated, IsValueType: false, IsReferenceType: false } parameter:
                annotated.Add(parameter);
                break;
            case IArrayTypeSymbol array:
                CollectAnnotatedTypeParameters(array.ElementType, annotated);
                break;
            case INamedTypeSymbol named:
                foreach (var argument in GetAllTypeArguments(named))
                {
                    CollectAnnotatedTypeParameters(argument, annotated);
                }

                break;
        }
    }

    private static string Escape(string name)
        => SyntaxFacts.GetKeywordKind(name) != SyntaxKind.None
            ? "@" + name
            : name;
}
