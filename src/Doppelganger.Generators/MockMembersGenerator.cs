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
/// of those the project names.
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

    private const string _mockName = "Doppelganger.Mock<T>";
    private const string _staticMockName = "Doppelganger.StaticMock<T>";

    // The sources of each mocked type, and of each type among them, with those of its base interfaces; see SymbolCache
    private static readonly SymbolCache<EquatableArray<SourceModel>> _mockedSources = new();
    private static readonly SymbolCache<SourceModel> _memberSources = new();
    private static readonly SymbolCache<SourceModel> _staticSources = new();
    private static readonly SymbolCache<SourceModel> _mockClassSources = new();

    public void Initialize(IncrementalGeneratorInitializationContext context)
    {
        // A type is mentioned many times, and every mention is looked at again for each compilation, so the mentions only
        // give the models of the sources, which are worked out once per type, and each distinct source is rendered in a
        // step of its own, again only when its model changes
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

        // Calls to the setup members in Setup and Verify lambdas, which are intercepted to report their matchers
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

        // The mock classes of the referenced static classes, such as System.IO.FileStaticMock for File, generated up front
        // without their setup members for every static class that gets one; the project's own static classes get none.
        // They are found once per referenced assembly (see StaticClassMocks); this step only gathers them for each
        // compilation, and as its result is compared by value, the source is only rendered again when the set changes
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

        // The setup members of the mock classes the project names, as in new FileStaticMock() or a field of that type
        var mockClassMembers = context.SyntaxProvider
            .CreateSyntaxProvider(
                predicate: static (node, _) => node is IdentifierNameSyntax { Identifier.ValueText: { Length: > 10 } name } && name.EndsWith(StaticClassMocks.Suffix, StringComparison.Ordinal),
                transform: static (context, cancellationToken) => StaticClassMocks.Resolve(context.SemanticModel, (IdentifierNameSyntax)context.Node, cancellationToken) is { } type
                    ? _mockClassSources.Get(type, context.SemanticModel.Compilation, StaticMembersEmitter.GetMockClassMembersSource)
                    : null)
            .Where(static s => s is not null)
            .Collect()

            // Hint names are unique ignoring case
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

        // The statics named in static mock lambdas, as s.Now or s.Parse(...), which a static mock records from its creation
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

        // The extension methods [assembly: MockExtensions(typeof(Enumerable))] declares, for every mocked type they apply
        // to, and the registration of those that lambdas name. Whether an extension clashes with a mocked type's own
        // members depends on all mocked types, and the attributes on the compilation's assembly, so this runs on both
        var mocked = context.SyntaxProvider
            .CreateSyntaxProvider(
                predicate: static (node, _) => node is GenericNameSyntax { TypeArgumentList.Arguments.Count: 1 },
                transform: static (context, cancellationToken) => GetMocked(context.SemanticModel.GetSymbolInfo(context.Node, cancellationToken).Symbol) as INamedTypeSymbol)
            .Where(static m => m is not null)
            .Collect();

        var namedExtensions = context.SyntaxProvider
            .CreateSyntaxProvider(
                predicate: static (node, _) => node is MemberAccessExpressionSyntax { Expression: IdentifierNameSyntax } && node.Ancestors().Any(static a => a is LambdaExpressionSyntax),
                transform: static (context, cancellationToken) => GetNamedExtension(context, cancellationToken))
            .Where(static n => n is not null)
            .Collect();

        var extensions = mocked.Combine(namedExtensions).Combine(context.CompilationProvider)
            .Select(static (input, _) => ExtensionMembersEmitter.Emit(input.Left.Left.Select(static m => m!), input.Left.Right.Select(static n => n!.Value), input.Right));

        // Worked out again for every compilation, but each receiver's source is only rendered again when it changes
        var extensionMembers = extensions
            .SelectMany(static (sources, _) => sources.Receivers.Items)
            .Select(static (source, _) => source.Render())
            .WithTrackingName(ExtensionMembersStep)
            .Collect()
            .Combine(extensions.Select(static (sources, _) => sources.Registration));

        context.RegisterSourceOutput(extensionMembers, static (context, sources) =>
        {
            foreach (var source in sources.Left)
            {
                context.AddSource(source.HintName, source.Text);
            }

            if (sources.Right is { } registration)
            {
                context.AddSource(registration.HintName, registration.Text);
            }
        });
    }

    // The type and member name of s.Name on IStaticMembers<T>, or on the members of a mock class generated for a static
    // class, when the type has a static of that name that gets a setup member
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

    // The first source of each hint name, in order
    private static ImmutableArray<SourceModel> Distinct(ImmutableArray<SourceModel> sources, StringComparer comparer)
    {
        var seen = new HashSet<string>(comparer);
        return [.. sources.Where(s => seen.Add(s.HintName))];
    }

    // The sources a mention of Mock<T> or StaticMock<T> gives, to be rendered
    private static EquatableArray<SourceModel> GetSources(GeneratorSyntaxContext context, CancellationToken cancellationToken)
    {
        var symbol = context.SemanticModel.GetSymbolInfo(context.Node, cancellationToken).Symbol;
        var compilation = context.SemanticModel.Compilation;

        // StaticMock<T> gets T's static members on IStaticMembers<T>; a type with type parameters, as in generic code, none
        if (symbol is INamedTypeSymbol { TypeArguments: [var staticType] } staticMock && staticMock.OriginalDefinition.ToDisplayString() == _staticMockName)
        {
            return staticType is INamedTypeSymbol named && !ContainsTypeParameter(named) && compilation.IsSymbolAccessibleWithin(named, compilation.Assembly)
                ? new([_staticSources.Get(named, compilation, StaticMembersEmitter.GetSource)])
                : default;
        }

        return GetMocked(symbol) is INamedTypeSymbol mocked ? _mockedSources.Get(mocked, compilation, GetMockedSources) : default;
    }

    // The sources of a type used as Mock<T>: its members, and an interface's base interfaces' each on their own
    private static EquatableArray<SourceModel> GetMockedSources(INamedTypeSymbol mocked, Compilation compilation)
    {
        // The Simulacra generator reports types that can't be mocked at the same call, which is a [SimulacrumGenerator] method.
        // An interface with type parameters, as in a generic helper, still gets setup members for its definition
        if (mocked is not { TypeKind: TypeKind.Interface or TypeKind.Delegate or TypeKind.Class } @interface
            || SourceGeneration.Proxyability.Check([mocked], out _, SourceGeneration.Isolation.IsReferenced(compilation)) == SourceGeneration.ProxyCheck.Unsupported)
        {
            return default;
        }

        // A class has all its members, those of base classes included, on its own receiver, and without the isolation
        // package, its constructors. One that can't be mocked, or has no constructor to call, is reported by the Simulacra
        // generator; with the isolation package, a sealed class needs none, as it is created without running one. A class
        // with type parameters, as in a generic helper, gets nothing
        if (@interface.TypeKind == TypeKind.Class)
        {
            return ContainsTypeParameter(@interface)
                || !compilation.IsSymbolAccessibleWithin(@interface, compilation.Assembly)
                || (SourceGeneration.Constructors.GetCallable(@interface, compilation.Assembly).IsEmpty && !(@interface.IsSealed && SourceGeneration.Isolation.IsReferenced(compilation)))
                ? default
                : new([_memberSources.Get(@interface, compilation, MembersEmitter.GetSource)]);
        }

        // Members of base interfaces are generated on their own receivers, which IMockedMembers<T> converts to. A
        // constructed interface, such as IRepository<Customer, int>, gets a receiver of exactly that type: a generic
        // receiver relies on type inference, which fails when an interface inherits several constructions of one base.
        // A delegate only has its Invoke method; the interfaces every delegate implements are not mocked
        return new([.. (@interface.TypeKind == TypeKind.Delegate ? [] : @interface.AllInterfaces).Prepend(@interface)
            .Select(static i => ContainsTypeParameter(i) ? i.OriginalDefinition : i)
            .Where(i => compilation.IsSymbolAccessibleWithin(i, compilation.Assembly))
            .Select(i => _memberSources.Get(i, compilation, MembersEmitter.GetSource))]);
    }

    // The type a Mock<T> creation or declaration names, or a helper marked [SimulacrumGenerator] that returns a mock, such
    // as Mock<T> MockOf<T>(), passes along
    private static ITypeSymbol? GetMocked(ISymbol? symbol) => symbol switch
    {
        INamedTypeSymbol type when type.OriginalDefinition.ToDisplayString() == _mockName => type.TypeArguments[0],
        IMethodSymbol { ReturnType: INamedTypeSymbol { TypeArguments: [var returned] } returnType } method
            when returnType.OriginalDefinition.ToDisplayString() == _mockName
                && method.OriginalDefinition.GetAttributes().Any(static a => a.AttributeClass?.ToDisplayString() == "Simulacra.SimulacrumGeneratorAttribute") => returned,
        _ => null,
    };

    // The mocked type of the lambda receiver in b.Name, where b is IMockedMembers<T>, which may name a mocked extension
    private static (INamedTypeSymbol Mocked, string Name)? GetNamedExtension(GeneratorSyntaxContext context, CancellationToken cancellationToken)
    {
        var access = (MemberAccessExpressionSyntax)context.Node;
        return context.SemanticModel.GetTypeInfo(access.Expression, cancellationToken).Type is INamedTypeSymbol { TypeArguments: [INamedTypeSymbol mocked] } receiver
            && receiver.OriginalDefinition.ToDisplayString() == "Doppelganger.IMockedMembers<T>"
            ? (mocked, access.Name.Identifier.ValueText)
            : null;
    }

    private static bool ContainsTypeParameter(ITypeSymbol type) => type switch
    {
        ITypeParameterSymbol => true,
        IArrayTypeSymbol array => ContainsTypeParameter(array.ElementType),
        IPointerTypeSymbol pointer => ContainsTypeParameter(pointer.PointedAtType),
        INamedTypeSymbol named => named.TypeArguments.Any(ContainsTypeParameter) || (named.ContainingType is { } containing && ContainsTypeParameter(containing)),
        _ => false,
    };
}
