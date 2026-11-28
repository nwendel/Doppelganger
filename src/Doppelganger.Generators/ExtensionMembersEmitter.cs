using System.Collections.Immutable;
using System.Text;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using Microsoft.CodeAnalysis.Text;

namespace Doppelganger.Generators;

/// <summary>
/// Emits setup members on <c>IMockedExtensions&lt;TReceiver&gt;</c> (Doppelganger.Isolation's) for the extension methods
/// that apply to the types the project calls <c>SetupExtension</c> or <c>VerifyExtension</c> on: every extension method
/// of the referenced assemblies that applies to the mocked type (see <see cref="ExtensionIndex"/>). Each extension goes
/// on the receiver type it applies to, so a <c>Mock&lt;IList&lt;int&gt;&gt;</c>, whose lambda gets an
/// <c>IMockedExtensions&lt;IList&lt;int&gt;&gt;</c>, sees <c>Any()</c> from
/// <c>Enumerable.Any&lt;TSource&gt;(IEnumerable&lt;TSource&gt;)</c> on <c>IMockedExtensions&lt;IEnumerable&lt;int&gt;&gt;</c>
/// through covariance. Also emits the registration of the extensions that the lambdas name, which a mock records from its
/// creation. The text is in <c>Templates/ExtensionMembers.scriban</c>.
/// </summary>
/// <remarks>
/// <para>
/// Classic <c>this</c> extension methods and the instance methods and properties of C# 14 extension blocks are included,
/// generic ones when unifying the receiver with the mocked type, one of its interfaces or base types gives all their type
/// arguments. Extensions whose receiver is a type parameter or a value type, static extension members, operators,
/// by-reference parameters, the signatures a mock can't box, and members that are hidden, experimental or obsolete as an
/// error are skipped.
/// </para>
/// <para>
/// The setup members are C# 14 extension members, one block per receiver type, so C# picks between them as it does on a
/// real object: of <c>Enumerable.Any</c> and <c>Queryable.Any</c> on an <c>IQueryable&lt;int&gt;</c>, the more specific
/// receiver. Two extensions with the same name and parameters for the same receiver type, from different classes, would
/// make the member ambiguous: of those, the one in scope where the project calls <c>SetupExtension</c> or
/// <c>VerifyExtension</c> is kept, and when that doesn't settle it, neither is generated and their use is reported
/// (DOPPEL007). An extension method that has the name of an extension property for the same mocked type is left out, as
/// the two would make each other ambiguous.
/// </para>
/// </remarks>
internal static class ExtensionMembersEmitter
{
    public const string ReceiverName = "Doppelganger.IMockedExtensions<T>";

    private const string _receiverMetadataName = "Doppelganger.IMockedExtensions`1";

    private static readonly SymbolDisplayFormat _format = MembersEmitter.Format;

    /// <summary>
    /// Reported where a lambda names an extension method that got no setup member, as two applied with the same name and
    /// parameters.
    /// </summary>
    public static readonly DiagnosticDescriptor AmbiguousExtension = new(
        id: "DOPPEL007",
        title: "Extension method has no setup member as two have the same parameters",
        messageFormat: "{0} has no setup member: {1} each have a {0} with the same parameters for {2}; import the namespace of the one the code under test calls where SetupExtension or VerifyExtension is called",
        category: "Doppelganger",
        defaultSeverity: DiagnosticSeverity.Warning,
        isEnabledByDefault: true,
        description: "Setup members are generated for the extension methods of every referenced assembly, whether a using brings them into scope or not. When two classes have an extension method with the same name and parameters for the same receiver type, the one in scope where the project calls SetupExtension or VerifyExtension for the mocked type is used; when neither or both are, neither gets a setup member.");

    /// <summary>
    /// Whether setup members are generated for extension methods: only with Doppelganger.Isolation, which has their receiver.
    /// </summary>
    public static bool IsEnabled(Compilation compilation) => compilation.GetTypeByMetadataName(_receiverMetadataName) is not null;

    /// <summary>
    /// What a call of <c>SetupExtension</c> or <c>VerifyExtension</c> on a <c>Mock&lt;T&gt;</c> gives: the extensions of
    /// <c>T</c>, and of the duplicates among them, those in scope at the call.
    /// </summary>
    public static ExtensionUse? GetUse(GeneratorSyntaxContext context, CancellationToken cancellationToken)
    {
        var invocation = (InvocationExpressionSyntax)context.Node;
        var access = (MemberAccessExpressionSyntax)invocation.Expression;
        var model = context.SemanticModel;
        var compilation = model.Compilation;

        // The receiver is bound, not the call, so the members are there while the lambda is still being written
        if (model.GetTypeInfo(access.Expression, cancellationToken).Type is not INamedTypeSymbol { TypeArguments: [INamedTypeSymbol mocked] } mock
            || mock.OriginalDefinition.ToDisplayString() != "Doppelganger.Mock<T>"
            || ContainsTypeParameter(mocked)
            || !IsEnabled(compilation))
        {
            return null;
        }

        var set = GetSet(mocked, compilation);
        var inScope = ImmutableArray.CreateBuilder<ScopedCandidate>();
        foreach (var receiver in set.Receivers.Items)
        {
            foreach (var group in receiver.Duplicates)
            {
                var classes = new HashSet<string>(
                    model.LookupSymbols(invocation.SpanStart, mocked, group.Name, includeReducedExtensionMethods: true).Select(GetClass).OfType<string>(),
                    StringComparer.Ordinal);
                inScope.AddRange(group.Candidates.Where(c => classes.Contains(c.Class)).Select(c => new ScopedCandidate(receiver.Key, group.Id, c.Class)));
            }
        }

        return new ExtensionUse(set, new(inScope.ToImmutable()));
    }

    /// <summary>
    /// <c>e.Name</c> in a lambda, where <c>e</c> is an <c>IMockedExtensions&lt;T&gt;</c>, which may name an extension
    /// method of <c>T</c>.
    /// </summary>
    public static NamedExtension? GetNamed(GeneratorSyntaxContext context, CancellationToken cancellationToken)
    {
        var access = (MemberAccessExpressionSyntax)context.Node;
        var model = context.SemanticModel;
        if (model.GetTypeInfo(access.Expression, cancellationToken).Type is not INamedTypeSymbol { TypeArguments: [INamedTypeSymbol mocked] } receiver
            || receiver.OriginalDefinition.ToDisplayString() != ReceiverName
            || ContainsTypeParameter(mocked))
        {
            return null;
        }

        var call = access.Parent is InvocationExpressionSyntax invocation && invocation.Expression == access ? invocation : null;
        var location = access.Name.GetLocation();
        return new NamedExtension(
            GetSet(mocked, model.Compilation),
            access.Name.Identifier.ValueText,
            call is not null,
            call?.ArgumentList.Arguments.Count ?? 0,
            new LocationInfo(location.SourceTree?.FilePath ?? string.Empty, location.SourceSpan, location.GetLineSpan().Span));
    }

    /// <summary>
    /// The extensions of the types the project uses, put together by receiver type: of duplicates, the one in scope at
    /// the uses, and none when that doesn't settle it; and extension methods named like an extension property of the
    /// same mocked type left out.
    /// </summary>
    public static ResolvedExtensions Resolve(ImmutableArray<ExtensionUse> uses)
    {
        var receivers = new SortedDictionary<string, ReceiverExtensions>(StringComparer.Ordinal);
        var inScope = new HashSet<ScopedCandidate>(uses.SelectMany(static u => u.InScope.Items));
        var sets = uses.Select(static u => u.Set).Distinct().ToList();
        foreach (var receiver in sets.SelectMany(static s => s.Receivers.Items))
        {
            receivers[receiver.Key] = receiver;
        }

        // Of the duplicates, the one in scope at some use, when only one is
        var chosen = new Dictionary<string, List<ExtensionEntry>>(StringComparer.Ordinal);
        var ambiguities = new List<Ambiguity>();
        foreach (var receiver in receivers.Values)
        {
            foreach (var group in receiver.Duplicates)
            {
                var found = group.Candidates.Where(c => inScope.Contains(new ScopedCandidate(receiver.Key, group.Id, c.Class))).ToList();
                if (found is [var only])
                {
                    if (!chosen.TryGetValue(receiver.Key, out var list))
                    {
                        chosen.Add(receiver.Key, list = []);
                    }

                    list.Add(only);
                }
                else
                {
                    ambiguities.Add(new Ambiguity(receiver.Key, receiver.Display, group.Name, group.IsProperty, group.Parameters, group.Required, string.Join(" and ", group.Candidates.Select(static c => c.Class).OrderBy(static c => c, StringComparer.Ordinal))));
                }
            }
        }

        // An extension property and an extension method of one name for the same mocked type would be ambiguous
        var dropped = new HashSet<(string Receiver, string Name)>();
        foreach (var set in sets)
        {
            var entries = set.Receivers.Items.SelectMany(r => r.Entries.Concat(chosen.TryGetValue(r.Key, out var list) ? list : []).Select(e => (r.Key, Entry: e))).ToList();
            var properties = new HashSet<string>(entries.Where(static e => e.Entry.IsProperty).Select(static e => e.Entry.Name), StringComparer.Ordinal);
            dropped.UnionWith(entries.Where(e => !e.Entry.IsProperty && properties.Contains(e.Entry.Name)).Select(static e => (e.Key, e.Entry.Name)));
        }

        var generated = new List<GeneratedReceiver>();
        var hintNames = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var receiver in receivers.Values)
        {
            var added = chosen.TryGetValue(receiver.Key, out var list) ? list : [];
            var entries = receiver.Entries.Concat(added).Where(e => e.IsProperty || !dropped.Contains((receiver.Key, e.Name))).ToList();
            if (entries.Count == 0)
            {
                continue;
            }

            // Two receiver types can only give the same class name when their names differ in punctuation alone
            var model = receiver.Model;
            var className = model.ClassName;
            for (var i = 2; !hintNames.Add(className); i++)
            {
                className = $"{model.ClassName}_{i}";
            }

            if (entries.Count != receiver.Entries.Count || added.Count > 0 || className != model.ClassName)
            {
                model = model with { ClassName = className, Members = new([.. OrderByClass(entries).Select(static e => e.Member)]) };
            }

            generated.Add(new GeneratedReceiver(receiver.Key, receiver.TypeOf, new(entries), model == receiver.Model ? receiver.Source : new SourceModel($"{className}.g.cs", "ExtensionMembers", model)));
        }

        return new ResolvedExtensions(new([.. generated]), new([.. ambiguities]));
    }

    /// <summary>
    /// The registration of the extensions the lambdas name, by the receiver type each was generated for, or null when
    /// they name none.
    /// </summary>
    public static GeneratedSource? EmitRegistration(ResolvedExtensions resolved, EquatableArray<NamedUse> named)
    {
        var receivers = resolved.Receivers.Items.ToDictionary(static r => r.Key, StringComparer.Ordinal);
        var registered = named.Items
            .SelectMany(n => n.Set.Receivers.Items
                .Select(r => receivers.TryGetValue(r.Key, out var generated) ? generated : null)
                .OfType<GeneratedReceiver>()
                .SelectMany(r => r.Entries.Where(e => e.Name == n.Name).Select(e => (r.TypeOf, e.Registration))))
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
            .AppendLine("    /// <summary>Tells mocks which extension methods the SetupExtension and VerifyExtension lambdas of this assembly name.</summary>")
            .AppendLine("    file static class ExtensionMockRegistration")
            .AppendLine("    {")
            .AppendLine("        [global::System.Runtime.CompilerServices.ModuleInitializer]")
            .AppendLine("        internal static void Register()")
            .AppendLine("        {");

        foreach (var group in registered.GroupBy(static r => r.TypeOf).OrderBy(static g => g.Key, StringComparer.Ordinal))
        {
            var delegates = group.Select(static r => r.Registration).OrderBy(static d => d, StringComparer.Ordinal);
            text.AppendLine($"            global::Doppelganger.Generated.ExtensionMockSupport.Register(typeof({group.Key}), {string.Join(", ", delegates)});");
        }

        return new GeneratedSource("DoppelgangerExtensionMocks.g.cs", text.AppendLine("        }").AppendLine("    }").AppendLine("}").ToString());
    }

    /// <summary>
    /// Reports the names in lambdas that may mean an extension method left out as a duplicate: one with that name, and
    /// parameters that fit the call's arguments, when no generated member of that name fits them.
    /// </summary>
    public static void ReportAmbiguities(SourceProductionContext context, ResolvedExtensions resolved, ImmutableArray<NamedExtension> named)
    {
        if (resolved.Ambiguities.Items.IsEmpty)
        {
            return;
        }

        var receivers = resolved.Receivers.Items.ToDictionary(static r => r.Key, StringComparer.Ordinal);
        foreach (var use in named)
        {
            var keys = use.Set.Receivers.Items.Select(static r => r.Key).ToList();
            bool Fits(bool isProperty, int parameters, int required)
                => use.IsCall ? !isProperty && use.Arguments <= parameters && use.Arguments >= required : isProperty;

            if (keys.Any(k => receivers.TryGetValue(k, out var r) && r.Entries.Any(e => e.Name == use.Name && Fits(e.IsProperty, e.Parameters, e.Required))))
            {
                continue;
            }

            foreach (var ambiguity in resolved.Ambiguities.Items.Where(a => a.Name == use.Name && keys.Contains(a.Receiver) && Fits(a.IsProperty, a.Parameters, a.Required)))
            {
                var location = Location.Create(use.Location.Path, use.Location.Span, use.Location.Lines);
                context.ReportDiagnostic(Diagnostic.Create(AmbiguousExtension, location, use.Name, ambiguity.Classes, ambiguity.ReceiverName));
            }
        }
    }

    // The extensions of a mocked type, for each receiver type it converts to that has any
    private static ExtensionSet GetSet(INamedTypeSymbol mocked, Compilation compilation)
        => new(new(ExtensionIndex.Get(mocked, compilation, GetReceiver)));

    // The static class an extension found by lookup is declared in
    private static string? GetClass(ISymbol symbol) => symbol switch
    {
        IMethodSymbol { MethodKind: MethodKind.ReducedExtension, ReducedFrom.ContainingType: { } type } => type.ToDisplayString(),
        { ContainingType: { IsExtension: true, ContainingType: { } type } } => type.ToDisplayString(),
        _ => null,
    };

    private static IEnumerable<ExtensionEntry> OrderByClass(IEnumerable<ExtensionEntry> entries) => entries.OrderBy(static e => e.Class, StringComparer.Ordinal);

    // The model of the setup members for the extensions of one receiver type, and the duplicates among them
    private static ReceiverExtensions? GetReceiver(INamedTypeSymbol receiver, IReadOnlyList<ExtensionIndex.Extension> extensions, Compilation compilation)
    {
        if (extensions.Count == 0)
        {
            return null;
        }

        var receiverType = receiver.ToDisplayString(_format);
        var key = receiver.ToDisplayString(SymbolDisplayFormat.FullyQualifiedFormat);
        var entries = new List<ExtensionEntry>();
        var duplicates = new List<DuplicateGroup>();
        foreach (var group in extensions.GroupBy(static e => (e.IsProperty, e.Name, e.Signature)))
        {
            var members = group.Select(e => GetEntry(e, receiverType)).ToList();
            if (members is [var only])
            {
                entries.Add(only);
            }
            else
            {
                duplicates.Add(new DuplicateGroup($"{(group.Key.IsProperty ? "property" : "method")} {group.Key.Name}({group.Key.Signature})", group.Key.Name, group.Key.IsProperty, members[0].Parameters, members[0].Required, new(OrderByClass(members))));
            }
        }

        var name = MembersEmitter.GetClassName(receiver);
        var className = name.Substring(0, name.Length - "MockMembers".Length) + "MockExtensions";
        var model = new ExtensionMembersModel(
            className,
            MembersEmitter.EscapeXml(receiver.OriginalDefinition.ToDisplayString()),
            receiver.IsGenericType ? $" as <c>{MembersEmitter.EscapeXml(receiver.ToDisplayString())}</c>" : string.Empty,
            receiverType,
            new([.. OrderByClass(entries).Select(static e => e.Member)]));
        return new ReceiverExtensions(
            key,
            receiver.ToDisplayString(),
            key,
            model,
            new SourceModel($"{className}.g.cs", "ExtensionMembers", model),
            new(entries),
            new(duplicates));
    }

    // The setup member of one extension, and the delegate its registration passes
    private static ExtensionEntry GetEntry(ExtensionIndex.Extension e, string receiverType)
    {
        var parameters = e.Parameters;
        var types = parameters.Select(static p => p.Type.ToDisplayString(_format)).ToList();
        var method = e.Implementation;
        var (kind, result) = MembersEmitter.GetResult(method.ReturnType, method.ReturnsVoid);
        var returnType = method.ReturnType.ToDisplayString(_format);
        var action = types.Count == 0 ? "global::System.Action" : $"global::System.Action<{string.Join(", ", types)}>";
        var exception = $"global::System.Func<{string.Join(", ", types.Append("global::System.Exception"))}>";
        var callback = result is null ? $"{action}, {exception}" : $"global::System.Func<{string.Join(", ", types.Append(result))}>, {action}, {exception}";
        var delegateTypes = string.Join(", ", types.Prepend(receiverType).Concat(method.ReturnsVoid ? [] : [returnType]));
        var implementation = $"{e.Class.ToDisplayString(SymbolDisplayFormat.FullyQualifiedFormat)}.{MembersEmitter.Escape(method.Name)}";
        var member = new ExtensionMemberModel(
            e.IsProperty ? "property" : "method",
            MembersEmitter.Escape(e.Name),
            $"{e.Class.Name}.{e.Name}",
            MembersEmitter.GetParameters(parameters, skipped: 1),
            result,
            callback,
            kind,
            returnType,
            method.ReturnsVoid ? $"global::System.Action<{delegateTypes}>" : $"global::System.Func<{delegateTypes}>",
            implementation,
            MembersEmitter.IsOblivious(method.Parameters, method.ReturnsVoid ? null : method.ReturnType));

        // The registration's delegate has the implementation's own parameter types, receiver first
        var registrationTypes = string.Join(", ", method.Parameters.Select(static p => p.Type.ToDisplayString(_format)).Concat(method.ReturnsVoid ? [] : [returnType]));
        var registration = $"new global::System.{(method.ReturnsVoid ? "Action" : "Func")}<{registrationTypes}>({implementation})";
        return new ExtensionEntry(
            e.Name,
            e.IsProperty,
            e.Class.ToDisplayString(),
            parameters.Length,
            parameters.Count(static p => !p.HasExplicitDefaultValue && !p.IsParams),
            member,
            registration);
    }

    private static bool ContainsTypeParameter(ITypeSymbol type) => type switch
    {
        ITypeParameterSymbol => true,
        IArrayTypeSymbol array => ContainsTypeParameter(array.ElementType),
        INamedTypeSymbol named => named.TypeArguments.Any(ContainsTypeParameter) || (named.ContainingType is { } containing && ContainsTypeParameter(containing)),
        _ => false,
    };

    /// <summary>
    /// The extensions of a mocked type, for each receiver type it converts to that has any.
    /// </summary>
    internal sealed record ExtensionSet(EquatableArray<ReceiverExtensions> Receivers);

    /// <summary>
    /// The extensions of one receiver type: <paramref name="Key"/> is its fully qualified name, without nullable
    /// annotations, <paramref name="Display"/> its name for messages and <paramref name="TypeOf"/> for a typeof.
    /// <paramref name="Model"/> and <paramref name="Source"/> have the setup members of <paramref name="Entries"/>, the
    /// extensions without duplicates; <paramref name="Duplicates"/> are those that have some.
    /// </summary>
    internal sealed record ReceiverExtensions(
        string Key,
        string Display,
        string TypeOf,
        ExtensionMembersModel Model,
        SourceModel Source,
        EquatableList<ExtensionEntry> Entries,
        EquatableList<DuplicateGroup> Duplicates);

    /// <summary>
    /// One extension: its name, whether it is a property, the static class that declares it, its number of parameters
    /// after the receiver and how many of those a call must pass, its setup member, and the delegate to it that its
    /// registration passes.
    /// </summary>
    internal sealed record ExtensionEntry(string Name, bool IsProperty, string Class, int Parameters, int Required, ExtensionMemberModel Member, string Registration);

    /// <summary>
    /// Extensions of several classes with the same name and parameters for one receiver type, identified by
    /// <paramref name="Id"/> within it.
    /// </summary>
    internal sealed record DuplicateGroup(string Id, string Name, bool IsProperty, int Parameters, int Required, EquatableList<ExtensionEntry> Candidates);

    /// <summary>
    /// A call of <c>SetupExtension</c> or <c>VerifyExtension</c>: the mocked type's extensions, and the duplicates that
    /// are in scope at the call.
    /// </summary>
    internal sealed record ExtensionUse(ExtensionSet Set, EquatableArray<ScopedCandidate> InScope);

    /// <summary>
    /// A duplicate, by its class, of the group <paramref name="Group"/> of the receiver type <paramref name="Receiver"/>.
    /// </summary>
    internal sealed record ScopedCandidate(string Receiver, string Group, string Class);

    /// <summary>
    /// <c>e.Name</c> in a lambda: the extensions of the mocked type, the name, whether it is called and with how many
    /// arguments, and where.
    /// </summary>
    internal sealed record NamedExtension(ExtensionSet Set, string Name, bool IsCall, int Arguments, LocationInfo Location);

    /// <summary>
    /// <c>e.Name</c> in a lambda, without where, for the registration, which doesn't change when the name moves.
    /// </summary>
    internal sealed record NamedUse(ExtensionSet Set, string Name);

    /// <summary>
    /// A location in a source file, compared by value.
    /// </summary>
    internal sealed record LocationInfo(string Path, TextSpan Span, LinePositionSpan Lines);

    /// <summary>
    /// The setup members to generate, by receiver type, and the duplicates that got none.
    /// </summary>
    internal sealed record ResolvedExtensions(EquatableArray<GeneratedReceiver> Receivers, EquatableArray<Ambiguity> Ambiguities);

    /// <summary>
    /// The extensions of one receiver type that get a setup member, and the source with those members.
    /// </summary>
    internal sealed record GeneratedReceiver(string Key, string TypeOf, EquatableList<ExtensionEntry> Entries, SourceModel Source);

    /// <summary>
    /// Duplicates that got no setup member: the receiver type, by key and for messages, the name, whether they are
    /// properties, their parameter counts, and the classes that declare them.
    /// </summary>
    internal sealed record Ambiguity(string Receiver, string ReceiverName, string Name, bool IsProperty, int Parameters, int Required, string Classes);
}
