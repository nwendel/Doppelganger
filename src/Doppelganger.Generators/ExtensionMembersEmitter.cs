using System.Collections.Immutable;
using System.Text;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using Microsoft.CodeAnalysis.Text;

namespace Doppelganger.Generators;

// Setup members on IMockedExtensions<TReceiver> for every referenced extension that applies to a type the project mocks
// or calls SetupExtension/VerifyExtension on (see ExtensionIndex). Each goes on its own receiver type, so Mock<IList<int>> sees
// Enumerable.Any via covariance on IMockedExtensions<IEnumerable<int>>.
//
// Generic extensions are included when unification gives all type arguments. Skipped: receivers that are type
// parameters or value types, static members, operators, unboxable signatures, and hidden, experimental or
// error-obsolete members.
//
// One extension block per receiver type, so C# picks like on a real object (Queryable.Any over Enumerable.Any on
// IQueryable<int>). Same-signature duplicates from different classes would be ambiguous: the one in scope at the call
// wins, otherwise neither is generated and DOPPEL007 is reported. A method named like an extension property on the same
// type is dropped.
internal static class ExtensionMembersEmitter
{
    public const string ReceiverName = "Doppelganger.IMockedExtensions<T>";

    private const string _receiverMetadataName = "Doppelganger.IMockedExtensions`1";

    private static readonly SymbolDisplayFormat _format = MembersEmitter.Format;

    public static readonly DiagnosticDescriptor AmbiguousExtension = new(
        id: "DOPPEL007",
        title: "Extension member has no setup member as two have the same parameters",
        messageFormat: "{0} has no setup member: {1} each have a {0} with the same parameters for {2}; import the namespace of the one the code under test calls where SetupExtension or VerifyExtension is called",
        category: "Doppelganger",
        defaultSeverity: DiagnosticSeverity.Warning,
        isEnabledByDefault: true,
        description: "Setup members are generated for the extension methods of every referenced assembly, and for a static mock the static extension members declared for its type, whether a using brings them into scope or not. When two classes have an extension member with the same name and parameters for the same receiver type, the one in scope where the project calls SetupExtension or VerifyExtension for the mocked type is used; when neither or both are, neither gets a setup member.");

    // Only with Doppelganger.Isolation, which has the receiver type
    public static bool IsEnabled(Compilation compilation) => compilation.GetTypeByMetadataName(_receiverMetadataName) is not null;

    public static ExtensionUse? GetUse(GeneratorSyntaxContext context, CancellationToken cancellationToken)
    {
        var invocation = (InvocationExpressionSyntax)context.Node;
        var access = (MemberAccessExpressionSyntax)invocation.Expression;
        var model = context.SemanticModel;
        var compilation = model.Compilation;

        // Bind the receiver, not the call, so members show up while the lambda is still being written
        if (model.GetTypeInfo(access.Expression, cancellationToken).Type is not INamedTypeSymbol { TypeArguments: [INamedTypeSymbol mocked] } mock
            || mock.OriginalDefinition.ToDisplayString() != "Doppelganger.Mock<T>"
            || ContainsTypeParameter(mocked)
            || !IsEnabled(compilation))
        {
            return null;
        }

        return GetUse(model, mocked, invocation.SpanStart);
    }

    // A type used as Mock<T> (see MockMembersGenerator.GetMocked): the extensions that apply to it, for the registration
    // that makes its mocks answer the user's own calls of them. Extensions on object are left out unless named, or every
    // mock would answer calls such as an assertion library's Should().
    public static ExtensionUse? GetUse(SemanticModel model, ITypeSymbol? mocked, int position, bool includeObject = true)
    {
        if (mocked is not INamedTypeSymbol named || ContainsTypeParameter(named) || !IsEnabled(model.Compilation))
        {
            return null;
        }

        var set = GetSet(named, model.Compilation);
        if (!includeObject)
        {
            set = new ExtensionSet(new([.. set.Receivers.Items.Where(static r => r.Key is not ("object" or "global::System.Object"))]));
        }

        var inScope = ImmutableArray.CreateBuilder<ScopedCandidate>();
        foreach (var receiver in set.Receivers.Items)
        {
            foreach (var group in receiver.Duplicates)
            {
                var classes = new HashSet<string>(
                    model.LookupSymbols(position, named, group.Name, includeReducedExtensionMethods: true).Select(GetClass).OfType<string>(),
                    StringComparer.Ordinal);
                inScope.AddRange(group.Candidates.Where(c => classes.Contains(c.Class)).Select(c => new ScopedCandidate(receiver.Key, group.Id, c.Class)));
            }
        }

        return new ExtensionUse(set, new(inScope.ToImmutable()));
    }

    // e.Name in a lambda on IMockedExtensions<T>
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

    public static ResolvedExtensions Resolve(ImmutableArray<ExtensionUse> uses)
    {
        var receivers = new SortedDictionary<string, ReceiverExtensions>(StringComparer.Ordinal);
        var inScope = new HashSet<ScopedCandidate>(uses.SelectMany(static u => u.InScope.Items));
        var sets = uses.Select(static u => u.Set).Distinct().ToList();
        foreach (var receiver in sets.SelectMany(static s => s.Receivers.Items))
        {
            receivers[receiver.Key] = receiver;
        }

        // Only when exactly one duplicate is in scope at some use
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

        // A property and a method with the same name on one mocked type would be ambiguous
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

            // Two receivers only share a class name if their names differ in punctuation alone
            var model = receiver.Model;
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

            if (entries.Count != receiver.Entries.Count || added.Count > 0 || className != model.ClassName)
            {
                model = model with { ClassName = className, Members = new([.. OrderByClass(entries).Select(static e => e.Member)]) };
            }

            generated.Add(new GeneratedReceiver(receiver.Key, receiver.TypeOf, new(entries), model == receiver.Model ? receiver.Source : new SourceModel($"{className}.g.cs", "ExtensionMembers", model)));
        }

        return new ResolvedExtensions(new([.. generated]), new([.. ambiguities]));
    }

    // All of them, for every receiver of a mocked type. Null when there are none.
    public static GeneratedSource? EmitRegistration(ResolvedExtensions resolved)
    {
        var registered = resolved.Receivers.Items
            .SelectMany(static r => r.Entries.Select(e => (r.TypeOf, e.Registration)))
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
            .AppendLine("    /// <summary>Tells mocks, before any test runs, the extension methods that apply to the types this assembly mocks.</summary>")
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

    // Names that may mean a dropped duplicate: same name, parameters fit the arguments, and no generated member fits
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

    private static ExtensionSet GetSet(INamedTypeSymbol mocked, Compilation compilation)
        => new(new(ExtensionIndex.Get(mocked, compilation, GetReceiver)));

    private static string? GetClass(ISymbol symbol) => symbol switch
    {
        IMethodSymbol { MethodKind: MethodKind.ReducedExtension, ReducedFrom.ContainingType: { } type } => type.ToDisplayString(),
        { ContainingType: { IsExtension: true, ContainingType: { } type } } => type.ToDisplayString(),
        _ => null,
    };

    private static IEnumerable<ExtensionEntry> OrderByClass(IEnumerable<ExtensionEntry> entries) => entries.OrderBy(static e => e.Class, StringComparer.Ordinal);

    private static ReceiverExtensions? GetReceiver(INamedTypeSymbol receiver, IReadOnlyList<ExtensionIndex.Extension> extensions, Compilation compilation)
    {
        if (extensions.Count == 0)
        {
            return null;
        }

        var receiverType = receiver.ToDisplayString(_format);
        var key = receiver.ToDisplayString(SymbolDisplayFormat.FullyQualifiedFormat);
        var name = MembersEmitter.GetClassName(receiver);
        var className = name.Substring(0, name.Length - "MockMembers".Length) + "MockExtensions";

        // Overloads that both have by-reference parameters get delegates of their own
        var byReference = extensions.Where(static e => MembersEmitter.HasByReference(e.Parameters)).ToList();
        string GetSuffix(ExtensionIndex.Extension extension)
            => byReference.Count(e => e.Name == extension.Name) > 1 ? byReference.IndexOf(extension).ToString(System.Globalization.CultureInfo.InvariantCulture) : string.Empty;

        var entries = new List<ExtensionEntry>();
        var duplicates = new List<DuplicateGroup>();
        foreach (var group in extensions.GroupBy(static e => (e.IsProperty, e.Name, e.Signature)))
        {
            var members = group.Select(e => GetEntry(e, receiverType, $"global::Doppelganger.{className}", GetSuffix(e))).ToList();
            if (members is [var only])
            {
                entries.Add(only);
            }
            else
            {
                duplicates.Add(new DuplicateGroup($"{(group.Key.IsProperty ? "property" : "method")} {group.Key.Name}({group.Key.Signature})", group.Key.Name, group.Key.IsProperty, members[0].Parameters, members[0].Required, new(OrderByClass(members))));
            }
        }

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

    // container is the class the delegates of a method with by-reference parameters are nested in, and suffix tells
    // those of overloads apart
    private static ExtensionEntry GetEntry(ExtensionIndex.Extension e, string receiverType, string container, string suffix)
    {
        var parameters = e.Parameters;
        var types = parameters.Select(static p => p.Type.ToDisplayString(_format)).ToList();
        var method = e.Implementation;
        var (kind, result) = MembersEmitter.GetResult(method.ReturnType, method.ReturnsVoid);
        var returnType = method.ReturnType.ToDisplayString(_format);
        var oblivious = MembersEmitter.IsOblivious(method.Parameters, method.ReturnsVoid ? null : method.ReturnType);
        var callbacks = new EquatableList<CallbackModel>();
        var callback = MembersEmitter.GetCallback(callbacks, container, [], e.Name, suffix, parameters, 1, result, oblivious);
        var delegateTypes = string.Join(", ", types.Prepend(receiverType).Concat(method.ReturnsVoid ? [] : [returnType]));
        var implementation = $"{e.Class.ToDisplayString(SymbolDisplayFormat.FullyQualifiedFormat)}.{MembersEmitter.Escape(method.Name)}";

        // A Func or Action can't have by-reference parameters: a delegate with the implementation's own parameters,
        // receiver first
        var byReference = MembersEmitter.HasByReference(parameters)
            ? MembersEmitter.AddDelegate(callbacks, container, [], e.Name, $"{e.Name}{suffix}Method", method.Parameters, 0, method.ReturnsVoid ? "void" : returnType, oblivious)
            : null;
        var member = new ExtensionMemberModel(
            e.IsProperty ? "property" : "method",
            MembersEmitter.Escape(e.Name),
            $"{e.Class.Name}.{e.Name}",
            MembersEmitter.GetParameters(parameters, skipped: 1),
            result,
            callback,
            kind,
            returnType,
            byReference ?? (method.ReturnsVoid ? $"global::System.Action<{delegateTypes}>" : $"global::System.Func<{delegateTypes}>"),
            implementation,
            oblivious,
            callbacks);

        // The implementation's own parameter types, receiver first
        var registrationTypes = string.Join(", ", method.Parameters.Select(static p => p.Type.ToDisplayString(_format)).Concat(method.ReturnsVoid ? [] : [returnType]));
        var registration = $"new {byReference ?? $"global::System.{(method.ReturnsVoid ? "Action" : "Func")}<{registrationTypes}>"}({implementation})";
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

    internal sealed record ExtensionSet(EquatableArray<ReceiverExtensions> Receivers);

    // Key is the fully qualified name without nullable annotations; Display is for messages. Entries are the
    // non-duplicates.
    internal sealed record ReceiverExtensions(
        string Key,
        string Display,
        string TypeOf,
        ExtensionMembersModel Model,
        SourceModel Source,
        EquatableList<ExtensionEntry> Entries,
        EquatableList<DuplicateGroup> Duplicates);

    internal sealed record ExtensionEntry(string Name, bool IsProperty, string Class, int Parameters, int Required, ExtensionMemberModel Member, string Registration);

    // Same name and parameters from several classes for one receiver
    internal sealed record DuplicateGroup(string Id, string Name, bool IsProperty, int Parameters, int Required, EquatableList<ExtensionEntry> Candidates);

    internal sealed record ExtensionUse(ExtensionSet Set, EquatableArray<ScopedCandidate> InScope);

    internal sealed record ScopedCandidate(string Receiver, string Group, string Class);

    internal sealed record NamedExtension(ExtensionSet Set, string Name, bool IsCall, int Arguments, LocationInfo Location);

    // Without the location, so the registration doesn't change when the name moves

    // Compared by value
    internal sealed record LocationInfo(string Path, TextSpan Span, LinePositionSpan Lines);

    internal sealed record ResolvedExtensions(EquatableArray<GeneratedReceiver> Receivers, EquatableArray<Ambiguity> Ambiguities);

    internal sealed record GeneratedReceiver(string Key, string TypeOf, EquatableList<ExtensionEntry> Entries, SourceModel Source);

    // Duplicates that got no setup member
    internal sealed record Ambiguity(string Receiver, string ReceiverName, string Name, bool IsProperty, int Parameters, int Required, string Classes);
}
