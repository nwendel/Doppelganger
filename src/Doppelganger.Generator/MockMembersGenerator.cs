using System.Collections.Immutable;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace Doppelganger.Generator;

/// <summary>
/// Finds every interface, delegate type or class used as <c>Mock&lt;T&gt;</c>, as in <c>new Mock&lt;T&gt;()</c> or a declaration
/// such as <c>Mock&lt;T&gt; mock = new()</c>, or returned as one by a marked helper, and generates its members on
/// <c>IMockedMembers&lt;T&gt;</c> for the lambdas passed to <c>Setup</c> and <c>Verify</c>, and a class's constructors on
/// <c>IMockConstructors&lt;T&gt;</c>.
/// </summary>
[Generator]
public sealed class MockMembersGenerator : IIncrementalGenerator
{
    private const string _mockName = "Doppelganger.Mock<T>";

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
    }

    private static ImmutableArray<GeneratedSource> GetSources(GeneratorSyntaxContext context, CancellationToken cancellationToken)
    {
        var mocked = context.SemanticModel.GetSymbolInfo(context.Node, cancellationToken).Symbol switch
        {
            INamedTypeSymbol type when type.OriginalDefinition.ToDisplayString() == _mockName => type.TypeArguments[0],

            // A helper marked [SimulacrumGenerator] that returns a mock, such as Mock<T> MockOf<T>(), passes its type along
            IMethodSymbol { ReturnType: INamedTypeSymbol { TypeArguments: [var returned] } returnType } method
                when returnType.OriginalDefinition.ToDisplayString() == _mockName
                    && method.OriginalDefinition.GetAttributes().Any(static a => a.AttributeClass?.ToDisplayString() == "Simulacra.SimulacrumGeneratorAttribute") => returned,
            _ => null,
        };

        // The Simulacra generator reports types that can't be mocked at the same call, which is a [SimulacrumGenerator] method.
        // An interface with type parameters, as in a generic helper, still gets setup members for its definition
        var compilation = context.SemanticModel.Compilation;
        if (mocked is not INamedTypeSymbol { TypeKind: TypeKind.Interface or TypeKind.Delegate or TypeKind.Class } @interface
            || SourceGeneration.Proxyability.Check([mocked], out _, SourceGeneration.Isolation.IsReferenced(compilation)) == SourceGeneration.ProxyCheck.Unsupported)
        {
            return [];
        }

        // A class has all its members, those of base classes included, on its own receiver, and its constructors. One that
        // can't be mocked, or has no constructor to call, is reported by the Simulacra generator. A class with type
        // parameters, as in a generic helper, gets nothing
        if (@interface.TypeKind == TypeKind.Class)
        {
            return ContainsTypeParameter(@interface)
                || !compilation.IsSymbolAccessibleWithin(@interface, compilation.Assembly)
                || SourceGeneration.Constructors.GetCallable(@interface, compilation.Assembly).IsEmpty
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

    private static bool ContainsTypeParameter(ITypeSymbol type) => type switch
    {
        ITypeParameterSymbol => true,
        IArrayTypeSymbol array => ContainsTypeParameter(array.ElementType),
        IPointerTypeSymbol pointer => ContainsTypeParameter(pointer.PointedAtType),
        INamedTypeSymbol named => named.TypeArguments.Any(ContainsTypeParameter) || (named.ContainingType is { } containing && ContainsTypeParameter(containing)),
        _ => false,
    };
}
