using System.Collections.Immutable;
using System.Diagnostics.CodeAnalysis;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace Simulacra.Generators;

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
        // Arguments that only bind once other generators have run, such as a lambda calling generated members, leave the
        // call with candidates rather than a symbol
        var symbolInfo = context.SemanticModel.GetSymbolInfo(context.Node, cancellationToken);
        if ((symbolInfo.Symbol ?? GetCandidate(context.Node, symbolInfo.CandidateSymbols)) is not IMethodSymbol method
            || method.OriginalDefinition.GetAttributes().FirstOrDefault(static a => a.AttributeClass?.ToDisplayString() == _generatorAttributeName) is not { } attribute)
        {
            return null;
        }

        // Calls inside other generic factories pass type parameters along, and their own callers are checked instead.
        // Only concrete interfaces, or a single concrete delegate type, get a simulacrum; anything else is reported here,
        // where it is passed, rather than failing when the simulacrum is created
        // A marked constructor takes the type arguments of the type it creates
        var typeArguments = method.MethodKind == MethodKind.Constructor ? method.ContainingType.TypeArguments : method.TypeArguments;
        switch (SourceGeneration.Proxyability.Check(typeArguments, out var reason, SourceGeneration.Isolation.IsReferenced(context.SemanticModel.Compilation)))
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

        if (interfaces is [{ TypeKind: TypeKind.Class } @class] && GetConstructorDiagnostic(context, @class, attribute) is { } constructorDiagnostic)
        {
            return new SimulacrumModel($"{constructorDiagnostic.Descriptor.Id}:{key}", nameParts, typeOfs, null, new[] { constructorDiagnostic }.ToEquatableArray());
        }

        var source = SimulacrumEmitter.Emit(interfaces, context.SemanticModel.Compilation, out var unsupported);
        var diagnostics = unsupported
            .Select(u => u.Split('|'))
            .Select(u => new DiagnosticInfo(SimulacraDiagnostics.UnsupportedMember, location, new[] { string.Join(", ", interfaces.Select(static t => t.ToDisplayString())), u[0], u[1] }.ToEquatableArray()))
            .ToEquatableArray();

        return new SimulacrumModel(key, nameParts, typeOfs, source, diagnostics, interfaces is [{ TypeKind: TypeKind.Class }], SourceGeneration.Isolation.IsReferenced(context.SemanticModel.Compilation));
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
            registrations.Add(new RegisteredSimulacrumModel(name, string.Join(", ", simulacrum.TypeOfExpressions), simulacrum.IsClass, simulacrum.IsIsolated));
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

    /// <summary>
    /// The one candidate whose parameters take the call's arguments by their shape: a lambda or anonymous method for a
    /// delegate parameter, and anything else for any other parameter. Overload resolution can't pick it while a lambda's
    /// body calls members that are not generated yet, such as <c>x =&gt; x.New("a")</c>.
    /// </summary>
    private static ISymbol? GetCandidate(SyntaxNode node, ImmutableArray<ISymbol> candidates)
    {
        var arguments = node switch
        {
            BaseObjectCreationExpressionSyntax creation => creation.ArgumentList?.Arguments,
            InvocationExpressionSyntax invocation => invocation.ArgumentList.Arguments,
            _ => null,
        };

        if (arguments is not { } list)
        {
            return null;
        }

        var matching = candidates.OfType<IMethodSymbol>()
            .Where(m => list.Count <= m.Parameters.Length && list.Count >= m.Parameters.Count(static p => !p.IsOptional && !p.IsParams)
                && list.Select((a, i) => (a.Expression is AnonymousFunctionExpressionSyntax) == (m.Parameters[i].Type.TypeKind == TypeKind.Delegate)).All(static fits => fits))
            .ToList();

        return matching is [var single] ? single : null;
    }

    /// <summary>
    /// Why a class can't be created where the [SimulacrumGenerator] method is called, or null when it can: it needs a
    /// constructor a derived class can call, and a method that passes the constructor and its arguments. With the
    /// isolation package, any [SimulacrumGenerator] method creates a class, without running a constructor; a derived
    /// simulacrum still needs one to declare its own, but a sealed class, created as itself, doesn't.
    /// </summary>
    private static DiagnosticInfo? GetConstructorDiagnostic(GeneratorSyntaxContext context, INamedTypeSymbol @class, AttributeData attribute)
    {
        var compilation = context.SemanticModel.Compilation;
        var constructors = SourceGeneration.Constructors.GetCallable(@class, compilation.Assembly);
        var location = context.Node.GetLocation();
        var isolated = SourceGeneration.Isolation.IsReferenced(compilation);
        var passesConstructor = attribute.NamedArguments.Any(static a => a is { Key: "ConstructorArguments", Value.Value: true });
        if (constructors.IsEmpty && (passesConstructor || !isolated || !@class.IsSealed))
        {
            var @interface = @class.AllInterfaces.FirstOrDefault(i => compilation.IsSymbolAccessibleWithin(i, compilation.Assembly));
            var hint = @interface is null
                ? @class.IsSealed
                    ? "give it a public constructor, or an internal one with [InternalsVisibleTo] for this assembly"
                    : "give it a public or protected constructor, or an internal one with [InternalsVisibleTo] for this assembly"
                : $"use an interface it implements instead, such as '{@interface.ToDisplayString()}'";
            return new DiagnosticInfo(SimulacraDiagnostics.NoCallableConstructor, location, new[] { @class.ToDisplayString(), hint }.ToEquatableArray());
        }

        // Without the isolation package, a class is always created with a constructor named explicitly, its parameterless
        // one included
        if (!passesConstructor && !isolated)
        {
            return new DiagnosticInfo(SimulacraDiagnostics.NoConstructorArguments, location, new[] { @class.ToDisplayString(), context.Node.ToString(), @class.ToDisplayString(SymbolDisplayFormat.MinimallyQualifiedFormat) }.ToEquatableArray());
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
