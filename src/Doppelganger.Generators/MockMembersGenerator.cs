using System.Collections.Immutable;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace Doppelganger.Generators;

/// <summary>
/// Finds every interface, delegate type or class used as <c>Mock&lt;T&gt;</c>, as in <c>new Mock&lt;T&gt;()</c> or a declaration
/// such as <c>Mock&lt;T&gt; mock = new()</c>, or returned as one by a marked helper, and generates its members on
/// <c>IMockedMembers&lt;T&gt;</c> for the lambdas passed to <c>Setup</c> and <c>Verify</c>, and without the isolation
/// package, a class's constructors on <c>IMockConstructors&lt;T&gt;</c>.
/// </summary>
[Generator]
public sealed class MockMembersGenerator : IIncrementalGenerator
{
    private const string _mockName = "Doppelganger.Mock<T>";
    private const string _staticMockName = "Doppelganger.StaticMock<T>";

    public void Initialize(IncrementalGeneratorInitializationContext context)
    {
        var sources = context.SyntaxProvider
            .CreateSyntaxProvider(
                predicate: static (node, _) => node is GenericNameSyntax { TypeArgumentList.Arguments.Count: > 0 },
                transform: static (context, cancellationToken) => GetSources(context, cancellationToken))
            .SelectMany(static (sources, _) => sources)
            .Collect();

        context.RegisterSourceOutput(sources, static (context, sources) =>
        {
            foreach (var source in sources.GroupBy(static s => s.HintName).Select(static g => g.First()))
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

        // The mock classes [assembly: StaticMock(typeof(File))] declares for static classes. The attributes are read from
        // the compilation's assembly, which every change invalidates; rendering them is cheap
        var mockClasses = context.CompilationProvider
            .Select(static (compilation, _) => SourceGeneration.StaticClassMocks.GetAll(compilation)
                .Where(static m => m.Problem is null)
                .Select(m => StaticMembersEmitter.EmitMockClass(m.Type!, m.Name, compilation))
                .ToImmutableArray());

        context.RegisterSourceOutput(mockClasses, static (context, sources) =>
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

        context.RegisterSourceOutput(extensions, static (context, sources) =>
        {
            foreach (var source in sources)
            {
                context.AddSource(source.HintName, source.Text);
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
        if (StaticMembersEmitter.FindMockClass(model, access.Expression, cancellationToken) is { Type: { } staticClass })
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
        return StaticMembersEmitter.GetSupportedMembers(type, model.Compilation).Any(m => m.Name == name)
            ? (type.ToDisplayString(SymbolDisplayFormat.FullyQualifiedFormat), name)
            : null;
    }

    private static ImmutableArray<GeneratedSource> GetSources(GeneratorSyntaxContext context, CancellationToken cancellationToken)
    {
        var symbol = context.SemanticModel.GetSymbolInfo(context.Node, cancellationToken).Symbol;

        // StaticMock<T> gets T's static members on IStaticMembers<T>; a type with type parameters, as in generic code, none
        if (symbol is INamedTypeSymbol { TypeArguments: [var staticType] } staticMock && staticMock.OriginalDefinition.ToDisplayString() == _staticMockName)
        {
            return staticType is INamedTypeSymbol named && !ContainsTypeParameter(named) && context.SemanticModel.Compilation.IsSymbolAccessibleWithin(named, context.SemanticModel.Compilation.Assembly)
                ? [StaticMembersEmitter.Emit(named, context.SemanticModel.Compilation)]
                : [];
        }

        var mocked = GetMocked(symbol);

        // The Simulacra generator reports types that can't be mocked at the same call, which is a [SimulacrumGenerator] method.
        // An interface with type parameters, as in a generic helper, still gets setup members for its definition
        var compilation = context.SemanticModel.Compilation;
        if (mocked is not INamedTypeSymbol { TypeKind: TypeKind.Interface or TypeKind.Delegate or TypeKind.Class } @interface
            || SourceGeneration.Proxyability.Check([mocked], out _, SourceGeneration.Isolation.IsReferenced(compilation)) == SourceGeneration.ProxyCheck.Unsupported)
        {
            return [];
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
                ? []
                : [MembersEmitter.Emit(@interface, compilation)];
        }

        // Members of base interfaces are generated on their own receivers, which IMockedMembers<T> converts to. A
        // constructed interface, such as IRepository<Customer, int>, gets a receiver of exactly that type: a generic
        // receiver relies on type inference, which fails when an interface inherits several constructions of one base.
        // A delegate only has its Invoke method; the interfaces every delegate implements are not mocked
        return [.. (@interface.TypeKind == TypeKind.Delegate ? [] : @interface.AllInterfaces).Prepend(@interface)
            .Select(static i => ContainsTypeParameter(i) ? i.OriginalDefinition : i)
            .Where(i => compilation.IsSymbolAccessibleWithin(i, compilation.Assembly))
            .Select(i => MembersEmitter.Emit(i, compilation))];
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
