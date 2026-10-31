using System.Collections.Immutable;
using System.Diagnostics.CodeAnalysis;
using System.Text;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace Simulacra.Generator;

/// <summary>
/// Finds calls to methods marked [SimulacrumGenerator] and generates a simulacrum for each set of interfaces they are called with.
/// </summary>
[Generator]
public sealed class SimulacraGenerator : IIncrementalGenerator
{
    private const string _generatorAttributeName = "Simulacra.SimulacrumGeneratorAttribute";

    public void Initialize(IncrementalGeneratorInitializationContext context)
    {
        var models = context.SyntaxProvider
            .CreateSyntaxProvider(
                predicate: static (node, _) => IsCandidate(node),
                transform: static (context, cancellationToken) => GetModel(context, cancellationToken))
            .Where(static model => model is not null)
            .Select(static (model, _) => model!)
            .Collect();

        context.RegisterSourceOutput(models, static (context, models) => Generate(context, models));
    }

    private static bool IsCandidate(SyntaxNode node) => node is InvocationExpressionSyntax
    {
        Expression: GenericNameSyntax or MemberAccessExpressionSyntax { Name: GenericNameSyntax }
    };

    private static SimulacrumModel? GetModel(GeneratorSyntaxContext context, CancellationToken cancellationToken)
    {
        if (context.SemanticModel.GetSymbolInfo(context.Node, cancellationToken).Symbol is not IMethodSymbol method
            || !method.OriginalDefinition.GetAttributes().Any(static a => a.AttributeClass?.ToDisplayString() == _generatorAttributeName))
        {
            return null;
        }

        // Calls inside other generic factories pass type parameters along; only concrete interfaces get a simulacrum
        var interfaces = method.TypeArguments.OfType<INamedTypeSymbol>().ToImmutableArray();
        if (interfaces.Length == 0
            || interfaces.Length != method.TypeArguments.Length
            || interfaces.Any(static t => t.TypeKind != TypeKind.Interface || ContainsTypeParameter(t)))
        {
            return null;
        }

        interfaces = interfaces
            .Distinct<INamedTypeSymbol>(SymbolEqualityComparer.Default)
            .OrderBy(SimulacrumEmitter.GetRuntimeName, StringComparer.Ordinal)
            .ToImmutableArray();

        var key = string.Join(";", interfaces.Select(SimulacrumEmitter.GetRuntimeName).Distinct());
        var nameParts = interfaces.Select(GetNamePart).ToEquatableArray();
        var typeOfs = interfaces.Select(SimulacrumEmitter.GetTypeOf).ToEquatableArray();
        var location = context.Node.GetLocation();

        var inaccessible = interfaces.FirstOrDefault(t => !context.SemanticModel.Compilation.IsSymbolAccessibleWithin(t, context.SemanticModel.Compilation.Assembly));
        if (inaccessible is not null)
        {
            var diagnostic = new DiagnosticInfo(SimulacraDiagnostics.InaccessibleInterface, location, new[] { inaccessible.ToDisplayString() }.ToEquatableArray());
            return new SimulacrumModel(key, nameParts, typeOfs, null, new[] { diagnostic }.ToEquatableArray());
        }

        var source = SimulacrumEmitter.Emit(interfaces, out var unsupported);
        var diagnostics = unsupported
            .Select(u => u.Split('|'))
            .Select(u => new DiagnosticInfo(SimulacraDiagnostics.UnsupportedMember, location, new[] { string.Join(", ", interfaces.Select(static t => t.ToDisplayString())), u[0], u[1] }.ToEquatableArray()))
            .ToEquatableArray();

        return new SimulacrumModel(key, nameParts, typeOfs, source, diagnostics);
    }

    [SuppressMessage("StyleCop.CSharp.ReadabilityRules", "SA1118:ParameterMustNotSpanMultipleLines", Justification = "Generated source is clearer as a raw string literal")]
    private static void Generate(SourceProductionContext context, ImmutableArray<SimulacrumModel> models)
    {
        foreach (var diagnostic in models.SelectMany(static m => m.Diagnostics))
        {
            context.ReportDiagnostic(diagnostic.ToDiagnostic());
        }

        var simulacra = models
            .Where(static m => m.ClassSource is not null)
            .GroupBy(static m => m.Key)
            .Select(static g => g.First())
            .OrderBy(static m => m.Key, StringComparer.Ordinal)
            .ToArray();

        if (simulacra.Length == 0)
        {
            return;
        }

        var names = new HashSet<string>(StringComparer.Ordinal);
        var registrations = new StringBuilder();
        foreach (var simulacrum in simulacra)
        {
            var baseName = string.Concat(simulacrum.NameParts) + "Simulacrum";
            var name = baseName;
            for (var i = 2; !names.Add(name); i++)
            {
                name = baseName + i;
            }

            context.AddSource($"{name}.g.cs", simulacrum.ClassSource!.Replace(SimulacrumEmitter.ClassNamePlaceholder, name));
            registrations.AppendLine($"            global::Simulacra.Simulacrum.Register([{string.Join(", ", simulacrum.TypeOfExpressions)}], static behaviors => new {name}(behaviors));");
        }

        context.AddSource("SimulacraRegistration.g.cs", $$"""
            // <auto-generated/>
            #nullable enable
            #pragma warning disable CS0612, CS0618, CA2255

            namespace Simulacra.Generated
            {
                internal static class SimulacraRegistration
                {
                    [global::System.Runtime.CompilerServices.ModuleInitializer]
                    internal static void Register()
                    {
            {{registrations}}        }
                }
            }

            """);
    }

    private static bool ContainsTypeParameter(ITypeSymbol type) => type switch
    {
        ITypeParameterSymbol => true,
        IArrayTypeSymbol array => ContainsTypeParameter(array.ElementType),
        INamedTypeSymbol named => named.TypeArguments.Any(ContainsTypeParameter) || (named.ContainingType is { } containing && ContainsTypeParameter(containing)),
        _ => false,
    };

    // ICalculator, IRepositoryOfString, IMapOfInt32AndString
    private static string GetNamePart(ITypeSymbol type) => type switch
    {
        INamedTypeSymbol { IsGenericType: true } named => named.Name + "Of" + string.Join("And", named.TypeArguments.Select(GetNamePart)),
        IArrayTypeSymbol array => GetNamePart(array.ElementType) + "Array",
        _ => type.Name,
    };
}
