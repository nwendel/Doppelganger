using System.Collections.Immutable;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using Microsoft.CodeAnalysis.Diagnostics;

namespace Doppelganger.Analyzers;

/// <summary>
/// Reports <c>Setup</c> and <c>Verify</c> lambdas that could make more than one call on the mock's members, and matchers
/// from <c>Arguments</c> used outside those lambdas. Everything else about a setup is checked by its types.
/// </summary>
[DiagnosticAnalyzer(LanguageNames.CSharp)]
public sealed class MockUsageAnalyzer : DiagnosticAnalyzer
{
    private const string _mockName = "Doppelganger.Mock<T>";
    private const string _staticMockName = "Doppelganger.StaticMock<T>";
    private const string _staticClassMockName = "Doppelganger.StaticClassMock<TMembers>";
    private const string _httpClientMockName = "Doppelganger.HttpClientMock";
    private const string _argumentsName = "Doppelganger.Arguments";

    public override ImmutableArray<DiagnosticDescriptor> SupportedDiagnostics { get; } = [DoppelgangerDiagnostics.LambdaNotExpression, DoppelgangerDiagnostics.MatcherOutsideLambda, DoppelgangerDiagnostics.UseGenericStaticMock, DoppelgangerDiagnostics.StaticMockNotGenerated];

    public override void Initialize(AnalysisContext context)
    {
        ArgumentGuard.ThrowIfNull(context, nameof(context));

        context.ConfigureGeneratedCodeAnalysis(GeneratedCodeAnalysisFlags.None);
        context.EnableConcurrentExecution();
        context.RegisterSyntaxNodeAction(Analyze, SyntaxKind.InvocationExpression);
        context.RegisterSyntaxNodeAction(AnalyzeStaticClassMock, SyntaxKind.Attribute);
    }

    private static void Analyze(SyntaxNodeAnalysisContext context)
    {
        var invocation = (InvocationExpressionSyntax)context.Node;

        // Arguments.Any<int>(), or Any<int>() and Not(0) through using static
        var name = invocation.Expression switch
        {
            MemberAccessExpressionSyntax access => access.Name.Identifier.ValueText,
            SimpleNameSyntax simple => simple.Identifier.ValueText,
            _ => null,
        };

        if (name is "Any" or "Not" or "Out")
        {
            AnalyzeMatcher(context, invocation);
            return;
        }

        if (invocation.Expression is not MemberAccessExpressionSyntax { Name.Identifier.ValueText: "Setup" or "Verify" }
            || !IsSetupOrVerify(context, invocation, out var method))
        {
            return;
        }

        // Only a single expression can't reach the members twice
        if (invocation.ArgumentList.Arguments.FirstOrDefault()?.Expression is { } argument
            && argument is not LambdaExpressionSyntax { ExpressionBody: not null })
        {
            context.ReportDiagnostic(Diagnostic.Create(DoppelgangerDiagnostics.LambdaNotExpression, argument.GetLocation(), method.Name));
        }
    }

    // [assembly: StaticMock(typeof(X))] declares a mock class for a static class; report the ones that aren't generated
    private static void AnalyzeStaticClassMock(SyntaxNodeAnalysisContext context)
    {
        var attribute = (AttributeSyntax)context.Node;
        if (attribute.Parent is not AttributeListSyntax { Target.Identifier.ValueText: "assembly" })
        {
            return;
        }

        foreach (var mock in SourceGeneration.StaticClassMocks.GetAll(context.SemanticModel.Compilation))
        {
            if (mock.Attribute.ApplicationSyntaxReference is not { } reference
                || reference.SyntaxTree != attribute.SyntaxTree
                || reference.Span != attribute.Span)
            {
                continue;
            }

            var location = attribute.GetLocation();
            var type = mock.Type?.ToDisplayString() ?? "the type";
            var reason = mock.Problem switch
            {
                SourceGeneration.StaticClassMockProblem.NotAType => "the attribute doesn't name a type",
                SourceGeneration.StaticClassMockProblem.Generic => "generic static classes can't be mocked yet",
                SourceGeneration.StaticClassMockProblem.Inaccessible => "the test project can't access it",
                SourceGeneration.StaticClassMockProblem.InvalidName => $"'{mock.Name}' isn't a valid class name",
                SourceGeneration.StaticClassMockProblem.DuplicateName => $"another [assembly: StaticMock] already generates {mock.Name}; set Name to tell them apart",
                SourceGeneration.StaticClassMockProblem.DuplicateType => "another [assembly: StaticMock] already generates its mock under another name; a class gets one mock",
                _ => null,
            };

            if (mock.Problem == SourceGeneration.StaticClassMockProblem.NotStatic)
            {
                context.ReportDiagnostic(Diagnostic.Create(DoppelgangerDiagnostics.UseGenericStaticMock, location, type));
            }
            else if (reason is not null)
            {
                context.ReportDiagnostic(Diagnostic.Create(DoppelgangerDiagnostics.StaticMockNotGenerated, location, type, reason));
            }
        }
    }

    // A matcher belongs in an argument of a mock member called in a lambda passed to Setup or Verify, which takes it
    private static void AnalyzeMatcher(SyntaxNodeAnalysisContext context, InvocationExpressionSyntax invocation)
    {
        if (context.SemanticModel.GetSymbolInfo(invocation, context.CancellationToken).Symbol is not IMethodSymbol matcher
            || matcher.ContainingType?.ToDisplayString() != _argumentsName)
        {
            return;
        }

        var takenByMember = IsArgumentOfMember(context, invocation);

        var lambda = invocation.Ancestors().OfType<LambdaExpressionSyntax>().FirstOrDefault();

        var outer = lambda?.Parent is ArgumentSyntax { Parent: ArgumentListSyntax list } ? list.Parent as InvocationExpressionSyntax : null;

        // A Setup or Verify that does not compile already has an error, and its lambda may not have bound either
        if (outer is not null && IsFailedSetupOrVerify(context, outer))
        {
            return;
        }

        var inLambda = outer is not null && IsSetupOrVerify(context, outer, out _);
        if (!takenByMember || !inLambda)
        {
            context.ReportDiagnostic(Diagnostic.Create(DoppelgangerDiagnostics.MatcherOutsideLambda, invocation.GetLocation(), matcher.Name));
        }
    }

    // Written directly as an argument of a mock member, or inside Arguments.Ref for a ref argument, where the generated
    // interceptor sees it; anywhere else its placeholder can't be told from a plain value
    private static bool IsArgumentOfMember(SyntaxNodeAnalysisContext context, ExpressionSyntax expression)
    {
        SyntaxNode node = expression;
        while (node.Parent is ParenthesizedExpressionSyntax or PostfixUnaryExpressionSyntax { RawKind: (int)SyntaxKind.SuppressNullableWarningExpression })
        {
            node = node.Parent;
        }

        if (node.Parent is not ArgumentSyntax { Parent: ArgumentListSyntax { Parent: InvocationExpressionSyntax call } })
        {
            return false;
        }

        if (call.Expression is MemberAccessExpressionSyntax access
            && IsMemberReceiver(context.SemanticModel.GetTypeInfo(access.Expression, context.CancellationToken).Type))
        {
            return true;
        }

        return context.SemanticModel.GetSymbolInfo(call, context.CancellationToken).Symbol is IMethodSymbol { Name: "Ref" } wrapper
            && wrapper.ContainingType?.ToDisplayString() == _argumentsName
            && IsArgumentOfMember(context, call);
    }

    // The mock's members, and the setters of its properties and indexers, which take arguments. They are recognized by
    // name rather than by their type parameters, which grow as setups gain features
    private static bool IsMemberReceiver(ITypeSymbol? type)
        => type is INamedTypeSymbol named
            && new[] { named }.Concat(named.AllInterfaces).Any(static t => t.ContainingNamespace?.ToDisplayString() == "Doppelganger"
                && t.Name is "IMockedMembers" or "IStaticMembers" or "IStaticClassMembers" or "IHttpRequests" or "IPropertySetter" or "IIndexerSetter");

    private static bool IsFailedSetupOrVerify(SyntaxNodeAnalysisContext context, InvocationExpressionSyntax invocation)
    {
        var info = context.SemanticModel.GetSymbolInfo(invocation, context.CancellationToken);
        return info.Symbol is null && info.CandidateSymbols.OfType<IMethodSymbol>().Any(IsSetupOrVerifyMethod);
    }

    private static bool IsSetupOrVerifyMethod(IMethodSymbol method)
        => method.Name is "Setup" or "Verify" && IsMock(method.ContainingType);

    private static bool IsSetupOrVerify(SyntaxNodeAnalysisContext context, InvocationExpressionSyntax invocation, out IMethodSymbol method)
    {
        method = null!;
        if (context.SemanticModel.GetSymbolInfo(invocation, context.CancellationToken).Symbol is not IMethodSymbol symbol
            || symbol.Name is not ("Setup" or "Verify")
            || !IsMock(symbol.ContainingType))
        {
            return false;
        }

        method = symbol;
        return true;
    }

    // Mock<T>, StaticMock<T>, the mock classes generated for static classes (derived from StaticClassMock), and
    // HttpClientMock from Doppelganger.HttpClient, whose lambdas work the same way
    private static bool IsMock(INamedTypeSymbol? type)
    {
        for (var current = type; current is not null; current = current.BaseType)
        {
            if (current.OriginalDefinition.ToDisplayString() is _mockName or _staticMockName or _staticClassMockName or _httpClientMockName)
            {
                return true;
            }
        }

        return false;
    }
}
