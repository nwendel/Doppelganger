using System.Collections.Immutable;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace Doppelganger.Generators;

/// <summary>
/// Finds every interface, delegate type or class used as <c>Mock&lt;T&gt;</c>, as in <c>new Mock&lt;T&gt;()</c> or a declaration
/// such as <c>Mock&lt;T&gt; mock = new()</c>, or returned as one by a marked helper, and generates its members on
/// <c>IMockedMembers&lt;T&gt;</c> for the lambdas passed to <c>Setup</c> and <c>Verify</c>, and without the isolation
/// package, a class's constructors on <c>IMockConstructors&lt;T&gt;</c>. With the isolation package, also generates a
/// mock class for every static class of the references, such as <c>System.IO.FileStaticMock</c>, and the setup members
/// of those the project names, and for every type the project calls <c>SetupExtension</c> or <c>VerifyExtension</c> on,
/// the setup members of the extension methods that apply to it on <c>IMockedExtensions&lt;T&gt;</c>, and for every type a
/// static mock's <c>SetupExtension</c> or <c>VerifyExtension</c> is called for, the setup members of the static
/// extension members declared for it on <c>IMockedStaticExtensions&lt;T&gt;</c>.
/// </summary>
[Generator]
public sealed class MockMembersGenerator : IIncrementalGenerator
{
    /// <summary>
    /// The hint name of the source with the mock classes of the referenced static classes.
    /// </summary>
    public const string ReferencedStaticClassMocksHintName = "StaticClassMocks.g.cs";

    /// <summary>
    /// The tracking name of the step that finds the referenced static classes that get a mock class.
    /// </summary>
    public const string ReferencedStaticClassesStep = "ReferencedStaticClasses";

    /// <summary>
    /// The tracking name of the step that renders the setup members of a type used as <c>Mock&lt;T&gt;</c> or
    /// <c>StaticMock&lt;T&gt;</c>, once per source.
    /// </summary>
    public const string SetupMembersStep = "SetupMembers";

    /// <summary>
    /// The tracking name of the step that renders the setup members of a mock class the project names, such as
    /// <c>FileStaticMock</c>, once per source.
    /// </summary>
    public const string MockClassMembersStep = "MockClassMembers";

    /// <summary>
    /// The tracking name of the step that renders the setup members of the extensions that apply to a receiver type, once
    /// per source.
    /// </summary>
    public const string ExtensionMembersStep = "ExtensionMembers";

    /// <summary>
    /// The tracking name of the step that finds the calls of <c>SetupExtension</c> and <c>VerifyExtension</c>, each
    /// giving the extensions of its mocked type.
    /// </summary>
    public const string ExtensionUsesStep = "ExtensionUses";

    /// <summary>
    /// The tracking name of the step that renders the setup members of the static extension members declared for a type,
    /// for a static mock's <c>SetupExtension</c> and <c>VerifyExtension</c>, once per source.
    /// </summary>
    public const string StaticExtensionMembersStep = "StaticExtensionMembers";

    /// <summary>
    /// The tracking name of the step that finds the calls of a static mock's <c>SetupExtension</c> and
    /// <c>VerifyExtension</c>, each giving the static extension members of its mocked type.
    /// </summary>
    public const string StaticExtensionUsesStep = "StaticExtensionUses";

    private const string _mockName = "Doppelganger.Mock<T>";
    private const string _staticMockName = "Doppelganger.StaticMock<T>";

    // See SymbolCache
    private static readonly SymbolCache<EquatableArray<SourceModel>> _mockedSources = new();
    private static readonly SymbolCache<SourceModel> _memberSources = new();
    private static readonly SymbolCache<SourceModel> _staticSources = new();
    private static readonly SymbolCache<SourceModel> _mockClassSources = new();

    public void Initialize(IncrementalGeneratorInitializationContext context)
    {
        // Mentions are revisited every compilation, so they only produce models (cached per type); each distinct source
        // is rendered in its own step, only when its model changes
        var sources = context.SyntaxProvider
            .CreateSyntaxProvider(
                predicate: static (node, _) => node is GenericNameSyntax { TypeArgumentList.Arguments.Count: > 0 },
                transform: static (context, cancellationToken) => GetSources(context, cancellationToken))
            .SelectMany(static (sources, _) => sources.Items)
            .Collect()
            .SelectMany(static (sources, _) => Distinct(sources, StringComparer.Ordinal))
            .Select(static (source, _) => source.Render())
            .WithTrackingName(SetupMembersStep)
            .Collect();

        context.RegisterSourceOutput(sources, static (context, sources) =>
        {
            foreach (var source in sources)
            {
                context.AddSource(source.HintName, source.Text);
            }
        });

        // Intercepted to report their matchers
        var interceptors = context.SyntaxProvider
            .CreateSyntaxProvider(
                predicate: static (node, _) => InterceptorEmitter.IsCandidate(node),
                transform: static (context, cancellationToken) => InterceptorEmitter.GetInterceptor(context, cancellationToken))
            .Where(static i => i is not null)
            .Collect();

        context.RegisterSourceOutput(interceptors, static (context, interceptors) =>
        {
            if (!interceptors.IsEmpty)
            {
                context.AddSource("DoppelgangerInterceptors.g.cs", InterceptorEmitter.Emit(interceptors!));
            }
        });

        // Mock classes for every referenced static class (e.g. System.IO.FileStaticMock), without setup members. Found
        // once per assembly (see StaticClassMocks); the result compares by value so it's only re-rendered when the set
        // changes.
        var referencedMockClasses = context.CompilationProvider
            .Select(static (compilation, cancellationToken) => StaticClassMocks.GetReferenced(compilation, cancellationToken))
            .WithTrackingName(ReferencedStaticClassesStep);

        context.RegisterSourceOutput(referencedMockClasses, static (context, classes) =>
        {
            if (!classes.Items.IsEmpty)
            {
                context.AddSource(ReferencedStaticClassMocksHintName, StaticMembersEmitter.EmitMockClasses(classes.Items));
            }
        });

        // Setup members for mock classes the project names, e.g. new FileStaticMock() or a field of that type
        var mockClassMembers = context.SyntaxProvider
            .CreateSyntaxProvider(
                predicate: static (node, _) => node is IdentifierNameSyntax { Identifier.ValueText: { Length: > 10 } name } && name.EndsWith(StaticClassMocks.Suffix, StringComparison.Ordinal),
                transform: static (context, cancellationToken) => StaticClassMocks.Resolve(context.SemanticModel, (IdentifierNameSyntax)context.Node, cancellationToken) is { } type
                    ? _mockClassSources.Get(type, context.SemanticModel.Compilation, StaticMembersEmitter.GetMockClassMembersSource)
                    : null)
            .Where(static s => s is not null)
            .Collect()

            // Hint names are case-insensitive
            .SelectMany(static (sources, _) => Distinct(sources!, StringComparer.OrdinalIgnoreCase))
            .Select(static (source, _) => source.Render())
            .WithTrackingName(MockClassMembersStep)
            .Collect();

        context.RegisterSourceOutput(mockClassMembers, static (context, sources) =>
        {
            foreach (var source in sources)
            {
                context.AddSource(source.HintName, source.Text);
            }
        });

        // Statics named in static mock lambdas (s.Now, s.Parse(...)), recorded from the mock's creation
        var named = context.SyntaxProvider
            .CreateSyntaxProvider(
                predicate: static (node, _) => node is MemberAccessExpressionSyntax { Expression: IdentifierNameSyntax } && node.Ancestors().Any(static a => a is LambdaExpressionSyntax),
                transform: static (context, cancellationToken) => GetNamedStatic(context, cancellationToken))
            .Where(static n => n is not null)
            .Collect();

        context.RegisterSourceOutput(named, static (context, named) =>
        {
            if (!named.IsEmpty)
            {
                context.AddSource("DoppelgangerStaticMocks.g.cs", StaticMembersEmitter.EmitRegistration(named.Select(static n => n!.Value)));
            }
        });

        // Extension methods for types the project calls SetupExtension/VerifyExtension on (see ExtensionIndex). Cached
        // while references don't change; duplicates resolved by what's in scope at the call.
        var extensionUses = context.SyntaxProvider
            .CreateSyntaxProvider(
                predicate: static (node, _) => node is InvocationExpressionSyntax { Expression: MemberAccessExpressionSyntax { Name.Identifier.ValueText: "SetupExtension" or "VerifyExtension" } },
                transform: static (context, cancellationToken) => ExtensionMembersEmitter.GetUse(context, cancellationToken))
            .Where(static u => u is not null)
            .WithTrackingName(ExtensionUsesStep)
            .Collect();

        // Each receiver's source only re-rendered when it changes
        var extensions = extensionUses.Select(static (uses, _) => ExtensionMembersEmitter.Resolve(uses!));
        var extensionMembers = extensions
            .SelectMany(static (resolved, _) => resolved.Receivers.Items)
            .Select(static (receiver, _) => receiver.Source.Render())
            .WithTrackingName(ExtensionMembersStep)
            .Collect();

        context.RegisterSourceOutput(extensionMembers, static (context, sources) =>
        {
            foreach (var source in sources)
            {
                context.AddSource(source.HintName, source.Text);
            }
        });

        // Extensions named in lambdas (e.Any), recorded from creation. Location only matters for duplicate reporting,
        // so it's left out here.
        var namedExtensions = context.SyntaxProvider
            .CreateSyntaxProvider(
                predicate: static (node, _) => node is MemberAccessExpressionSyntax { Expression: IdentifierNameSyntax } && node.Ancestors().Any(static a => a is LambdaExpressionSyntax),
                transform: static (context, cancellationToken) => ExtensionMembersEmitter.GetNamed(context, cancellationToken))
            .Where(static n => n is not null)
            .Collect();

        var registration = extensions
            .Combine(namedExtensions.Select(static (named, _) => new EquatableArray<ExtensionMembersEmitter.NamedUse>([.. named.Select(static n => new ExtensionMembersEmitter.NamedUse(n!.Set, n.Name)).Distinct()])))
            .Select(static (input, _) => ExtensionMembersEmitter.EmitRegistration(input.Left, input.Right));

        context.RegisterSourceOutput(registration, static (context, registration) =>
        {
            if (registration is not null)
            {
                context.AddSource(registration.HintName, registration.Text);
            }
        });

        context.RegisterSourceOutput(extensions.Combine(namedExtensions), static (context, input) => ExtensionMembersEmitter.ReportAmbiguities(context, input.Left, input.Right!));

        // Static extension members for types the project calls a static mock's SetupExtension/VerifyExtension on, the
        // same way: on use only, cached while references don't change, duplicates resolved by what's in scope
        var staticExtensionUses = context.SyntaxProvider
            .CreateSyntaxProvider(
                predicate: static (node, _) => node is InvocationExpressionSyntax { Expression: MemberAccessExpressionSyntax { Name.Identifier.ValueText: "SetupExtension" or "VerifyExtension" } },
                transform: static (context, cancellationToken) => StaticExtensionMembersEmitter.GetUse(context, cancellationToken))
            .Where(static u => u is not null)
            .WithTrackingName(StaticExtensionUsesStep)
            .Collect();

        var staticExtensions = staticExtensionUses.Select(static (uses, _) => StaticExtensionMembersEmitter.Resolve(uses!));
        var staticExtensionMembers = staticExtensions
            .SelectMany(static (resolved, _) => resolved.Types.Items)
            .Select(static (type, _) => type.Source.Render())
            .WithTrackingName(StaticExtensionMembersStep)
            .Collect();

        context.RegisterSourceOutput(staticExtensionMembers, static (context, sources) =>
        {
            foreach (var source in sources)
            {
                context.AddSource(source.HintName, source.Text);
            }
        });

        // Static extension members named in lambdas (e.Tomorrow), recorded from the mock's creation
        var namedStaticExtensions = context.SyntaxProvider
            .CreateSyntaxProvider(
                predicate: static (node, _) => node is MemberAccessExpressionSyntax { Expression: IdentifierNameSyntax } && node.Ancestors().Any(static a => a is LambdaExpressionSyntax),
                transform: static (context, cancellationToken) => StaticExtensionMembersEmitter.GetNamed(context, cancellationToken))
            .Where(static n => n is not null)
            .Collect();

        var staticRegistration = staticExtensions
            .Combine(namedStaticExtensions.Select(static (named, _) => new EquatableArray<StaticExtensionMembersEmitter.NamedStaticUse>([.. named.Select(static n => new StaticExtensionMembersEmitter.NamedStaticUse(n!.Key, n.Name)).Distinct()])))
            .Select(static (input, _) => StaticExtensionMembersEmitter.EmitRegistration(input.Left, input.Right));

        context.RegisterSourceOutput(staticRegistration, static (context, registration) =>
        {
            if (registration is not null)
            {
                context.AddSource(registration.HintName, registration.Text);
            }
        });

        context.RegisterSourceOutput(staticExtensions.Combine(namedStaticExtensions), static (context, input) => StaticExtensionMembersEmitter.ReportAmbiguities(context, input.Left, input.Right!));
    }

    private static (string Type, string Name)? GetNamedStatic(GeneratorSyntaxContext context, CancellationToken cancellationToken)
    {
        var access = (MemberAccessExpressionSyntax)context.Node;
        var model = context.SemanticModel;
        INamedTypeSymbol type;
        if (StaticMembersEmitter.FindMockClass(model, access.Expression, cancellationToken) is { } staticClass)
        {
            type = staticClass;
        }
        else if (model.GetTypeInfo(access.Expression, cancellationToken).Type is INamedTypeSymbol { TypeArguments: [INamedTypeSymbol typeArgument] } receiver
            && receiver.OriginalDefinition.ToDisplayString() == StaticMembersEmitter.ReceiverName
            && !ContainsTypeParameter(typeArgument))
        {
            type = typeArgument;
        }
        else
        {
            return null;
        }

        var name = access.Name.Identifier.ValueText;
        return StaticMembersEmitter.HasSupportedMember(type, name, model.Compilation)
            ? (type.ToDisplayString(SymbolDisplayFormat.FullyQualifiedFormat), name)
            : null;
    }

    // First of each hint name, in order
    private static ImmutableArray<SourceModel> Distinct(ImmutableArray<SourceModel> sources, StringComparer comparer)
    {
        var seen = new HashSet<string>(comparer);
        return [.. sources.Where(s => seen.Add(s.HintName))];
    }

    private static EquatableArray<SourceModel> GetSources(GeneratorSyntaxContext context, CancellationToken cancellationToken)
    {
        var symbol = context.SemanticModel.GetSymbolInfo(context.Node, cancellationToken).Symbol;
        var compilation = context.SemanticModel.Compilation;

        // Generic code (type parameters) gets none
        if (symbol is INamedTypeSymbol { TypeArguments: [var staticType] } staticMock && staticMock.OriginalDefinition.ToDisplayString() == _staticMockName)
        {
            return staticType is INamedTypeSymbol named && !ContainsTypeParameter(named) && compilation.IsSymbolAccessibleWithin(named, compilation.Assembly)
                ? new([_staticSources.Get(named, compilation, StaticMembersEmitter.GetSource)])
                : default;
        }

        return GetMocked(symbol) is INamedTypeSymbol mocked ? _mockedSources.Get(mocked, compilation, GetMockedSources) : default;
    }

    // Interfaces get each base interface as a separate source
    private static EquatableArray<SourceModel> GetMockedSources(INamedTypeSymbol mocked, Compilation compilation)
    {
        // Unmockable types are reported by the Simulacra generator. Generic helpers still get members for the
        // definition.
        if (mocked is not { TypeKind: TypeKind.Interface or TypeKind.Delegate or TypeKind.Class } @interface
            || SourceGeneration.Proxyability.Check([mocked], out _, SourceGeneration.Isolation.IsReferenced(compilation)) == SourceGeneration.ProxyCheck.Unsupported)
        {
            return default;
        }

        // All members on one receiver, plus constructors without isolation. Unmockable classes are reported by the
        // Simulacra generator. Generic helper classes get nothing.
        if (@interface.TypeKind == TypeKind.Class)
        {
            var skip = ContainsTypeParameter(@interface)
                || !compilation.IsSymbolAccessibleWithin(@interface, compilation.Assembly)
                || (SourceGeneration.Constructors.GetCallable(@interface, compilation.Assembly).IsEmpty && !(@interface.IsSealed && SourceGeneration.Isolation.IsReferenced(compilation)));
            return skip ? default : new([_memberSources.Get(@interface, compilation, MembersEmitter.GetSource)]);
        }

        // Base interfaces get their own receivers, which IMockedMembers<T> converts to. Constructed interfaces get
        // exact receivers, since inference fails when several constructions of one base are inherited. Delegates only
        // get Invoke.
        var sources = (@interface.TypeKind == TypeKind.Delegate ? [] : @interface.AllInterfaces).Prepend(@interface)
            .Select(static i => ContainsTypeParameter(i) ? i.OriginalDefinition : i)
            .Where(i => compilation.IsSymbolAccessibleWithin(i, compilation.Assembly))
            .Select(i => _memberSources.Get(i, compilation, MembersEmitter.GetSource));
        return new([.. sources]);
    }

    // Includes [SimulacrumGenerator] helpers like Mock<T> MockOf<T>()
    private static ITypeSymbol? GetMocked(ISymbol? symbol) => symbol switch
    {
        INamedTypeSymbol type when type.OriginalDefinition.ToDisplayString() == _mockName => type.TypeArguments[0],
        IMethodSymbol { ReturnType: INamedTypeSymbol { TypeArguments: [var returned] } returnType } method
            when returnType.OriginalDefinition.ToDisplayString() == _mockName
                && method.OriginalDefinition.GetAttributes().Any(static a => a.AttributeClass?.ToDisplayString() == "Simulacra.SimulacrumGeneratorAttribute") => returned,
        _ => null,
    };

    private static bool ContainsTypeParameter(ITypeSymbol type) => type switch
    {
        ITypeParameterSymbol => true,
        IArrayTypeSymbol array => ContainsTypeParameter(array.ElementType),
        IPointerTypeSymbol pointer => ContainsTypeParameter(pointer.PointedAtType),
        INamedTypeSymbol named => named.TypeArguments.Any(ContainsTypeParameter) || (named.ContainingType is { } containing && ContainsTypeParameter(containing)),
        _ => false,
    };
}
