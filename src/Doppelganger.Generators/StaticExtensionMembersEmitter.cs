using System.Collections.Immutable;
using System.Text;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace Doppelganger.Generators;

// Setup members on IMockedStaticExtensions<T> for the static extension members (C# 14 extension blocks) of the referenced
// assemblies declared for a type the project calls a static mock's SetupExtension/VerifyExtension on (see
// ExtensionIndex.GetStatic), or creates a static mock of. T is the type for StaticMock<T>, and the nested Members class for a generated static class
// mock, such as FileStaticMock.Members, since a static class can't be a type argument.
//
// Exact type only, non-generic blocks and members, and not hidden, experimental or error-obsolete.
// One named like one of the type's own statics is left out, as the own static wins. Same-signature duplicates from
// different classes: the one in scope at the call wins, otherwise neither is generated and DOPPEL007 is reported. A
// method named like a property for the same type is dropped.
internal static class StaticExtensionMembersEmitter
{
    public const string ReceiverName = "Doppelganger.IMockedStaticExtensions<T>";

    private const string _receiverMetadataName = "Doppelganger.IMockedStaticExtensions`1";

    private const string _staticMockName = "Doppelganger.StaticMock<T>";

    private static readonly SymbolDisplayFormat _format = MembersEmitter.Format;

    // Only with a Doppelganger.Isolation that has the receiver type
    public static bool IsEnabled(Compilation compilation) => compilation.GetTypeByMetadataName(_receiverMetadataName) is not null;

    // file.SetupExtension(...) on a StaticMock<T> or a generated static class mock
    public static StaticExtensionUse? GetUse(GeneratorSyntaxContext context, CancellationToken cancellationToken)
    {
        var invocation = (InvocationExpressionSyntax)context.Node;
        var access = (MemberAccessExpressionSyntax)invocation.Expression;
        var model = context.SemanticModel;
        var compilation = model.Compilation;

        // Bind the receiver, not the call, so members show up while the lambda is still being written
        return FindMocked(model, access.Expression, invocation.SpanStart, cancellationToken) is { } extended && IsEnabled(compilation)
            ? GetUse(model, extended, invocation.SpanStart)
            : null;
    }

    // new StaticMock<T>(), new FileStaticMock(), or new() of either: the mocked type, and its static extension members
    public static CreatedStaticMock? GetCreated(GeneratorSyntaxContext context, CancellationToken cancellationToken)
    {
        var creation = (BaseObjectCreationExpressionSyntax)context.Node;
        var model = context.SemanticModel;
        if (FindMocked(model, creation, creation.SpanStart, cancellationToken) is not { } extended)
        {
            return null;
        }

        var use = IsEnabled(model.Compilation) ? GetUse(model, extended, creation.SpanStart) : null;
        return new CreatedStaticMock(extended.ToDisplayString(SymbolDisplayFormat.FullyQualifiedFormat), use);
    }

    // Duplicates are resolved by what's in scope at position
    private static StaticExtensionUse? GetUse(SemanticModel model, INamedTypeSymbol extended, int position)
    {
        if (GetSet(extended, model.Compilation) is not { } set)
        {
            return null;
        }

        var inScope = ImmutableArray.CreateBuilder<ExtensionMembersEmitter.ScopedCandidate>();
        foreach (var group in set.Duplicates)
        {
            var classes = new HashSet<string>(
                model.LookupSymbols(position, extended, group.Name, includeReducedExtensionMethods: true).Select(GetClass).OfType<string>(),
                StringComparer.Ordinal);
            inScope.AddRange(group.Candidates.Where(c => classes.Contains(c.Class)).Select(c => new ExtensionMembersEmitter.ScopedCandidate(set.Key, group.Id, c.Class)));
        }

        return new StaticExtensionUse(set, new(inScope.ToImmutable()));
    }

    // e.Name in a SetupExtension or VerifyExtension lambda of a static mock
    public static NamedStaticExtension? GetNamed(GeneratorSyntaxContext context, CancellationToken cancellationToken)
    {
        var access = (MemberAccessExpressionSyntax)context.Node;
        var model = context.SemanticModel;
        if (FindReceiver(model, access.Expression, cancellationToken) is not { } receiver)
        {
            return null;
        }

        var call = access.Parent is InvocationExpressionSyntax invocation && invocation.Expression == access ? invocation : null;
        var location = access.Name.GetLocation();
        return new NamedStaticExtension(
            receiver.Extended.ToDisplayString(SymbolDisplayFormat.FullyQualifiedFormat),
            access.Name.Identifier.ValueText,
            call is not null,
            call?.ArgumentList.Arguments.Count ?? 0,
            new ExtensionMembersEmitter.LocationInfo(location.SourceTree?.FilePath ?? string.Empty, location.SourceSpan, location.GetLineSpan().Span));
    }

    // The type whose static extensions a lambda's receiver (e in e => e.Tomorrow) stands for, and the receiver's type as
    // the generated members declare it. IMockedStaticExtensions<T> binds for StaticMock<T>; a generated mock class doesn't,
    // so its lambda is found by the call it's passed to.
    public static (INamedTypeSymbol Extended, string Receiver)? FindReceiver(SemanticModel model, ExpressionSyntax receiver, CancellationToken cancellationToken)
    {
        if (model.GetTypeInfo(receiver, cancellationToken).Type is INamedTypeSymbol { TypeArguments: [INamedTypeSymbol extended] } type
            && type.OriginalDefinition.ToDisplayString() == ReceiverName)
        {
            return IsSupported(extended) ? (extended, GetReceiverType(extended)) : null;
        }

        return StaticMembersEmitter.FindMockClass(model, receiver, cancellationToken, extension: true) is { } mocked ? (mocked, GetReceiverType(mocked)) : null;
    }

    // Null when the type has none
    public static StaticExtensionSet? GetSet(INamedTypeSymbol extended, Compilation compilation)
        => ExtensionIndex.GetStatic(extended, compilation, CreateSet);

    public static ResolvedStaticExtensions Resolve(ImmutableArray<StaticExtensionUse> uses)
    {
        var sets = new SortedDictionary<string, StaticExtensionSet>(StringComparer.Ordinal);
        foreach (var use in uses)
        {
            sets[use.Set.Key] = use.Set;
        }

        var inScope = new HashSet<ExtensionMembersEmitter.ScopedCandidate>(uses.SelectMany(static u => u.InScope.Items));
        var generated = new List<GeneratedType>();
        var ambiguities = new List<ExtensionMembersEmitter.Ambiguity>();
        var hintNames = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var set in sets.Values)
        {
            // Only when exactly one duplicate is in scope at some use
            var entries = new List<StaticEntry>(set.Entries);
            foreach (var group in set.Duplicates)
            {
                var found = group.Candidates.Where(c => inScope.Contains(new ExtensionMembersEmitter.ScopedCandidate(set.Key, group.Id, c.Class))).ToList();
                if (found is [var only])
                {
                    entries.Add(only);
                }
                else
                {
                    ambiguities.Add(new ExtensionMembersEmitter.Ambiguity(set.Key, set.Display, group.Name, group.IsProperty, group.Parameters, group.Required, string.Join(" and ", group.Candidates.Select(static c => c.Class).OrderBy(static c => c, StringComparer.Ordinal))));
                }
            }

            // A property and a method with the same name would be ambiguous
            var properties = new HashSet<string>(entries.Where(static e => e.IsProperty).Select(static e => e.Name), StringComparer.Ordinal);
            entries = [.. OrderByClass(entries.Where(e => e.IsProperty || !properties.Contains(e.Name)))];
            if (entries.Count == 0)
            {
                continue;
            }

            // Two types only share a class name if their names differ in punctuation alone
            var model = set.Model;
            var className = model.ClassName;
            for (var i = 2; !hintNames.Add(className); i++)
            {
                className = $"{model.ClassName}_{i}";
            }

            // Their delegates are named by the class
            if (className != model.ClassName)
            {
                entries.RemoveAll(static e => e.Member.Callbacks.Count > 0);
            }

            model = model with { ClassName = className, Members = new(entries.Select(static e => e.Member)) };
            generated.Add(new GeneratedType(set.Key, set.TypeOf, new(entries), new SourceModel($"{className}.g.cs", "StaticExtensionMembers", model)));
        }

        return new ResolvedStaticExtensions(new([.. generated]), new([.. ambiguities]));
    }

    // All of them, for every type a static mock is created or used for. Null when there are none.
    public static GeneratedSource? EmitRegistration(ResolvedStaticExtensions resolved)
    {
        var registered = resolved.Types.Items
            .SelectMany(static t => t.Entries.SelectMany(e => e.Registrations.Select(r => (t.TypeOf, Registration: r))))
            .Distinct()
            .ToList();
        if (registered.Count == 0)
        {
            return null;
        }

        var text = new StringBuilder()
            .AppendLine("// <auto-generated/>")
            .AppendLine("#pragma warning disable")
            .AppendLine("#nullable enable")
            .AppendLine()
            .AppendLine("namespace Doppelganger")
            .AppendLine("{")
            .AppendLine("    /// <summary>Tells static mocks, before any test runs, the static extension members declared for the types this assembly mocks.</summary>")
            .AppendLine("    file static class StaticExtensionMockRegistration")
            .AppendLine("    {")
            .AppendLine("        [global::System.Runtime.CompilerServices.ModuleInitializer]")
            .AppendLine("        internal static void Register()")
            .AppendLine("        {");

        foreach (var group in registered.GroupBy(static r => r.TypeOf).OrderBy(static g => g.Key, StringComparer.Ordinal))
        {
            var delegates = group.Select(static r => r.Registration).OrderBy(static d => d, StringComparer.Ordinal);
            text.AppendLine($"            global::Doppelganger.Generated.StaticMockSupport.RegisterExtensions(typeof({group.Key}), {string.Join(", ", delegates)});");
        }

        return new GeneratedSource("DoppelgangerStaticExtensionMocks.g.cs", text.AppendLine("        }").AppendLine("    }").AppendLine("}").ToString());
    }

    // Names that may mean a dropped duplicate: same name, parameters fit the arguments, and no generated member fits
    public static void ReportAmbiguities(SourceProductionContext context, ResolvedStaticExtensions resolved, ImmutableArray<NamedStaticExtension> named)
    {
        if (resolved.Ambiguities.Items.IsEmpty)
        {
            return;
        }

        var types = resolved.Types.Items.ToDictionary(static t => t.Key, StringComparer.Ordinal);
        foreach (var use in named)
        {
            bool Fits(bool isProperty, int parameters, int required)
                => use.IsCall ? !isProperty && use.Arguments <= parameters && use.Arguments >= required : isProperty;

            if (types.TryGetValue(use.Key, out var type) && type.Entries.Any(e => e.Name == use.Name && Fits(e.IsProperty, e.Parameters, e.Required)))
            {
                continue;
            }

            foreach (var ambiguity in resolved.Ambiguities.Items.Where(a => a.Name == use.Name && a.Receiver == use.Key && Fits(a.IsProperty, a.Parameters, a.Required)))
            {
                var location = Location.Create(use.Location.Path, use.Location.Span, use.Location.Lines);
                context.ReportDiagnostic(Diagnostic.Create(ExtensionMembersEmitter.AmbiguousExtension, location, use.Name, ambiguity.Classes, ambiguity.ReceiverName));
            }
        }
    }

    // The receiver of SetupExtension, or a creation: StaticMock<T>, or a generated mock class, which doesn't bind in the
    // compilation the generator sees
    private static INamedTypeSymbol? FindMocked(SemanticModel model, ExpressionSyntax receiver, int position, CancellationToken cancellationToken)
        => model.GetTypeInfo(receiver, cancellationToken).Type switch
        {
            INamedTypeSymbol { TypeArguments: [INamedTypeSymbol extended] } mock when mock.OriginalDefinition.ToDisplayString() == _staticMockName
                => IsSupported(extended) ? extended : null,
            { TypeKind: TypeKind.Error } mock => StaticClassMocks.Resolve(model, position, mock.Name, mock.ContainingNamespace),
            _ => null,
        };

    // Generic types only as constructed ones, such as StaticMock<Cache<int>>
    private static bool IsSupported(INamedTypeSymbol type)
        => type is { IsStatic: false, IsUnboundGenericType: false } && type.TypeKind != TypeKind.Error && !MockMembersGenerator.ContainsTypeParameter(type);

    // A static class stands in as its mock class's Members
    private static string GetReceiverType(INamedTypeSymbol extended)
        => extended.IsStatic ? StaticMembersEmitter.GetMockClassName(extended) + ".Members" : extended.ToDisplayString(_format);

    private static string? GetClass(ISymbol symbol) => symbol is { ContainingType: { IsExtension: true, ContainingType: { } type } } ? type.ToDisplayString() : null;

    private static IEnumerable<StaticEntry> OrderByClass(IEnumerable<StaticEntry> entries) => entries.OrderBy(static e => e.Class, StringComparer.Ordinal);

    private static StaticExtensionSet? CreateSet(INamedTypeSymbol extended, IReadOnlyList<ExtensionIndex.StaticExtension> extensions, Compilation compilation)
    {
        if (extensions.Count == 0)
        {
            return null;
        }

        var name = StaticMembersEmitter.GetClassName(extended);
        var className = name.Substring(0, name.Length - "StaticMembers".Length) + "StaticExtensions";

        // Overloads that both have by-reference parameters get delegates of their own
        var byReference = extensions.Where(static e => MembersEmitter.HasByReference(e.Parameters)).ToList();
        string GetSuffix(ExtensionIndex.StaticExtension extension)
            => byReference.Count(e => e.Name == extension.Name) > 1 ? byReference.IndexOf(extension).ToString(System.Globalization.CultureInfo.InvariantCulture) : string.Empty;

        var entries = new List<StaticEntry>();
        var duplicates = new List<StaticDuplicateGroup>();
        foreach (var group in extensions.GroupBy(static e => (e.IsProperty, e.Name, e.Signature)))
        {
            var members = group.Select(e => GetEntry(e, $"global::Doppelganger.{className}", GetSuffix(e))).ToList();
            if (members is [var only])
            {
                entries.Add(only);
            }
            else
            {
                duplicates.Add(new StaticDuplicateGroup($"{(group.Key.IsProperty ? "property" : "method")} {group.Key.Name}({group.Key.Signature})", group.Key.Name, group.Key.IsProperty, members[0].Parameters, members[0].Required, new(OrderByClass(members))));
            }
        }

        var key = extended.ToDisplayString(SymbolDisplayFormat.FullyQualifiedFormat);
        var model = new StaticExtensionMembersModel(
            className,
            MembersEmitter.EscapeXml(extended.ToDisplayString()),
            GetReceiverType(extended),
            new(OrderByClass(entries).Select(static e => e.Member)));
        return new StaticExtensionSet(key, extended.ToDisplayString(), key, model, new(entries), new(duplicates));
    }

    // container is the class the delegates of a member with by-reference parameters are nested in, and suffix tells
    // those of overloads apart
    private static StaticEntry GetEntry(ExtensionIndex.StaticExtension e, string container, string suffix)
    {
        var declaring = e.Class.ToDisplayString(SymbolDisplayFormat.FullyQualifiedFormat);
        var member = $"{e.Class.Name}.{e.Name}";
        if (e.Member is IPropertySymbol property)
        {
            var type = property.Type.ToDisplayString(_format);
            var getter = e.Getter is { } get ? $"new global::System.Func<{type}>({declaring}.{get.Name})" : null;
            var setter = e.Setter is { } set ? $"new global::System.Action<{type}>({declaring}.{set.Name})" : null;
            var propertyModel = new StaticExtensionMemberModel("property", MembersEmitter.Escape(e.Name), member, [], null, string.Empty, "Value", type, null, getter, setter, MembersEmitter.IsOblivious([], property.Type), []);
            return new StaticEntry(e.Name, true, e.Class.ToDisplayString(), declaring, string.Empty, 0, 0, propertyModel, new(new[] { getter, setter }.OfType<string>()), null);
        }

        var method = e.Implementation!;
        var types = method.Parameters.Select(static p => p.Type.ToDisplayString(_format)).ToList();
        var (kind, result) = MembersEmitter.GetResult(method.ReturnType, method.ReturnsVoid);
        var oblivious = MembersEmitter.IsOblivious(method.Parameters, method.ReturnsVoid ? null : method.ReturnType);
        var callbacks = new EquatableList<CallbackModel>();
        var callback = MembersEmitter.GetCallback(callbacks, container, [], e.Name, suffix, method.Parameters, 0, result, oblivious);
        var delegateTypes = types.Concat(method.ReturnsVoid ? [] : [method.ReturnType.ToDisplayString(_format)]).ToList();

        // A Func or Action can't have by-reference parameters
        var delegateType = MembersEmitter.HasByReference(method.Parameters)
            ? MembersEmitter.AddDelegate(callbacks, container, [], e.Name, $"{e.Name}{suffix}Method", method.Parameters, 0, method.ReturnsVoid ? "void" : method.ReturnType.ToDisplayString(_format), oblivious)
            : method.ReturnsVoid
                ? (delegateTypes.Count == 0 ? "global::System.Action" : $"global::System.Action<{string.Join(", ", delegateTypes)}>")
                : $"global::System.Func<{string.Join(", ", delegateTypes)}>";
        var implementation = $"new {delegateType}({declaring}.{MembersEmitter.Escape(method.Name)})";
        var methodModel = new StaticExtensionMemberModel(
            "method",
            MembersEmitter.Escape(e.Name),
            member,
            MembersEmitter.GetParameters(method.Parameters),
            result,
            callback,
            kind,
            string.Empty,
            implementation,
            null,
            null,
            oblivious,
            callbacks);
        return new StaticEntry(
            e.Name,
            false,
            e.Class.ToDisplayString(),
            declaring,
            e.Signature,
            method.Parameters.Length,
            method.Parameters.Count(static p => !p.HasExplicitDefaultValue && !p.IsParams),
            methodModel,
            new([implementation]),
            result is null ? $"global::Doppelganger.IVoidSetup<{callback}>" : $"global::Doppelganger.ISetup<{result}, {callback}>");
    }

    // Key is the type's fully qualified name; Display is for messages. Entries are the non-duplicates.
    internal sealed record StaticExtensionSet(
        string Key,
        string Display,
        string TypeOf,
        StaticExtensionMembersModel Model,
        EquatableList<StaticEntry> Entries,
        EquatableList<StaticDuplicateGroup> Duplicates);

    // QualifiedClass binds the implementation for interceptors; SetupType is the generated method's type, null for
    // properties
    internal sealed record StaticEntry(
        string Name,
        bool IsProperty,
        string Class,
        string QualifiedClass,
        string Signature,
        int Parameters,
        int Required,
        StaticExtensionMemberModel Member,
        EquatableList<string> Registrations,
        string? SetupType);

    // Same name and parameters from several classes for one type
    internal sealed record StaticDuplicateGroup(string Id, string Name, bool IsProperty, int Parameters, int Required, EquatableList<StaticEntry> Candidates);

    internal sealed record StaticExtensionUse(StaticExtensionSet Set, EquatableArray<ExtensionMembersEmitter.ScopedCandidate> InScope);

    internal sealed record NamedStaticExtension(string Key, string Name, bool IsCall, int Arguments, ExtensionMembersEmitter.LocationInfo Location);

    // TypeOf is the mocked type for typeof; Use is null when no static extension members are declared for it
    internal sealed record CreatedStaticMock(string TypeOf, StaticExtensionUse? Use);

    internal sealed record ResolvedStaticExtensions(EquatableArray<GeneratedType> Types, EquatableArray<ExtensionMembersEmitter.Ambiguity> Ambiguities);

    internal sealed record GeneratedType(string Key, string TypeOf, EquatableList<StaticEntry> Entries, SourceModel Source);
}
