using System.Collections.Immutable;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace Doppelganger.Generator;

/// <summary>
/// Finds every interface used as <c>Mock&lt;T&gt;</c> or <c>Mock.Of&lt;T&gt;()</c>, and generates its members on
/// <c>IMockedMembers&lt;T&gt;</c> for the lambdas passed to <c>Setup</c> and <c>Verify</c>.
/// </summary>
[Generator]
public sealed class MockMembersGenerator : IIncrementalGenerator
{
    private const string _mockName = "Doppelganger.Mock<T>";
    private const string _factoryName = "Doppelganger.Mock";

    public void Initialize(IncrementalGeneratorInitializationContext context)
    {
        var sources = context.SyntaxProvider
            .CreateSyntaxProvider(
                predicate: static (node, _) => node is GenericNameSyntax { TypeArgumentList.Arguments.Count: 1, Identifier.ValueText: "Mock" or "Of" },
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
    }

    private static ImmutableArray<GeneratedSource> GetSources(GeneratorSyntaxContext context, CancellationToken cancellationToken)
    {
        var mocked = context.SemanticModel.GetSymbolInfo(context.Node, cancellationToken).Symbol switch
        {
            INamedTypeSymbol type when type.OriginalDefinition.ToDisplayString() == _mockName => type.TypeArguments[0],
            IMethodSymbol { Name: "Of" } method when method.ContainingType.ToDisplayString() == _factoryName => method.TypeArguments[0],
            _ => null,
        };

        if (mocked is not INamedTypeSymbol { TypeKind: TypeKind.Interface } @interface)
        {
            return [];
        }

        // Members of base interfaces are generated on their own receivers, which IMockedMembers<T> converts to
        var compilation = context.SemanticModel.Compilation;
        return [.. @interface.AllInterfaces.Prepend(@interface)
            .Select(static i => i.OriginalDefinition)
            .Where(i => compilation.IsSymbolAccessibleWithin(i, compilation.Assembly))
            .Select(MembersEmitter.Emit)];
    }
}
