using System.Collections.Immutable;
using System.Diagnostics.CodeAnalysis;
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

    // Calls of generic methods, and creations, explicit or target-typed, whose constructor may be marked
    private static bool IsCandidate(SyntaxNode node)
        => node is ObjectCreationExpressionSyntax or ImplicitObjectCreationExpressionSyntax
            or InvocationExpressionSyntax { Expression: GenericNameSyntax or MemberAccessExpressionSyntax { Name: GenericNameSyntax } };

    private static SimulacrumModel? GetModel(GeneratorSyntaxContext context, CancellationToken cancellationToken)
    {
        if (context.SemanticModel.GetSymbolInfo(context.Node, cancellationToken).Symbol is not IMethodSymbol method
            || !method.OriginalDefinition.GetAttributes().Any(static a => a.AttributeClass?.ToDisplayString() == _generatorAttributeName))
        {
            return null;
        }

        // Calls inside other generic factories pass type parameters along, and their own callers are checked instead.
        // Only concrete interfaces, or a single concrete delegate type, get a simulacrum; anything else is reported here,
        // where it is passed, rather than failing when the simulacrum is created
        // A marked constructor takes the type arguments of the type it creates
        var typeArguments = method.MethodKind == MethodKind.Constructor ? method.ContainingType.TypeArguments : method.TypeArguments;
        switch (SourceGeneration.Proxyability.Check(typeArguments, out var reason))
        {
            case SourceGeneration.ProxyCheck.Deferred:
                if (GetUnmarkedTypeParameter(method, typeArguments) is not { } unmarked)
                {
                    return null;
                }

                var unmarkedDiagnostic = new DiagnosticInfo(SimulacraDiagnostics.UnmarkedTypeParameter, context.Node.GetLocation(), new[] { unmarked }.ToEquatableArray());
                return new SimulacrumModel($"unmarked:{unmarked}", Array.Empty<string>().ToEquatableArray(), Array.Empty<string>().ToEquatableArray(), null, new[] { unmarkedDiagnostic }.ToEquatableArray());
            case SourceGeneration.ProxyCheck.Unsupported:
                var unsupportedDiagnostic = new DiagnosticInfo(SimulacraDiagnostics.UnsupportedType, context.Node.GetLocation(), new[] { reason! }.ToEquatableArray());
                return new SimulacrumModel($"unsupported:{reason}", Array.Empty<string>().ToEquatableArray(), Array.Empty<string>().ToEquatableArray(), null, new[] { unsupportedDiagnostic }.ToEquatableArray());
        }

        var interfaces = typeArguments.OfType<INamedTypeSymbol>().ToImmutableArray();
        if (interfaces.Length == 0)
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

        var source = SimulacrumEmitter.Emit(interfaces, context.SemanticModel.Compilation, out var unsupported);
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
        var registrations = new List<RegisteredSimulacrumModel>();
        foreach (var simulacrum in simulacra)
        {
            var baseName = string.Concat(simulacrum.NameParts) + "Simulacrum";
            var name = baseName;
            for (var i = 2; !names.Add(name); i++)
            {
                name = baseName + i;
            }

            context.AddSource($"{name}.g.cs", simulacrum.ClassSource!.Replace(SimulacrumEmitter.ClassNamePlaceholder, name));
            registrations.Add(new RegisteredSimulacrumModel(name, string.Join(", ", simulacrum.TypeOfExpressions)));
        }

        context.AddSource("SimulacraRegistration.g.cs", Templates.Templates.Render("Registration", new RegistrationModel(registrations)));
    }

    /// <summary>
    /// Why a call with a type parameter gets no simulacrum anywhere, or null when it does: the type parameter must belong
    /// to a method that is itself a [SimulacrumGenerator] method, or to a type whose constructors all are, so the generator
    /// sees the concrete types at its calls or creations.
    /// </summary>
    private static string? GetUnmarkedTypeParameter(IMethodSymbol method, ImmutableArray<ITypeSymbol> typeArguments)
    {
        var arguments = string.Join(", ", typeArguments.Select(static t => t.ToDisplayString()));
        var call = method.MethodKind == MethodKind.Constructor ? $"new {method.ContainingType.Name}<{arguments}>()" : $"{method.ContainingType.Name}.{method.Name}<{arguments}>";
        foreach (var parameter in typeArguments.SelectMany(GetTypeParameters).Distinct<ITypeParameterSymbol>(SymbolEqualityComparer.Default))
        {
            switch (parameter)
            {
                case { DeclaringMethod: { } declaring } when !IsMarked(declaring):
                    var name = declaring.OriginalDefinition.ToDisplayString(SymbolDisplayFormat.CSharpShortErrorMessageFormat);
                    return $"'{call}' is called with type parameter '{parameter.Name}' of '{name}', so no simulacrum is generated for its callers; mark '{name}' with [SimulacrumGenerator] so they get one and are checked";
                case { DeclaringType: { } type } when !type.InstanceConstructors.All(IsMarked):
                    return $"'{call}' is called with type parameter '{parameter.Name}' of the generic type '{type.ToDisplayString(SymbolDisplayFormat.CSharpShortErrorMessageFormat)}', so no simulacrum can be generated for it; mark all of '{type.ToDisplayString(SymbolDisplayFormat.CSharpShortErrorMessageFormat)}'s constructors with [SimulacrumGenerator], or take the type as a type parameter of a marked method";
            }
        }

        return null;
    }

    private static bool IsMarked(IMethodSymbol method)
        => !method.IsImplicitlyDeclared && method.OriginalDefinition.GetAttributes().Any(static a => a.AttributeClass?.ToDisplayString() == _generatorAttributeName);

    private static IEnumerable<ITypeParameterSymbol> GetTypeParameters(ITypeSymbol type) => type switch
    {
        ITypeParameterSymbol parameter => [parameter],
        IArrayTypeSymbol array => GetTypeParameters(array.ElementType),
        INamedTypeSymbol named => named.TypeArguments.SelectMany(GetTypeParameters).Concat(named.ContainingType is { } containing ? GetTypeParameters(containing) : []),
        _ => [],
    };

    // ICalculator, IRepositoryOfString, IMapOfInt32AndString
    private static string GetNamePart(ITypeSymbol type) => type switch
    {
        INamedTypeSymbol { IsGenericType: true } named => named.Name + "Of" + string.Join("And", named.TypeArguments.Select(GetNamePart)),
        IArrayTypeSymbol array => GetNamePart(array.ElementType) + "Array",
        _ => type.Name,
    };
}
