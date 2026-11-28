using System.Collections.Immutable;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using Microsoft.CodeAnalysis.Diagnostics;

namespace Doppelganger.Analyzers;

/// <summary>
/// Reports <c>Setup</c> and <c>Verify</c> lambdas, and those of Doppelganger.Isolation's <c>SetupExtension</c> and
/// <c>VerifyExtension</c>, that could make more than one call on the mock's members, and matchers from <c>Arguments</c>
/// used outside those lambdas, and <c>StaticMock&lt;T&gt;</c> of a static class, which has a generated mock class instead.
/// Everything else about a setup is checked by its types.
/// </summary>
[DiagnosticAnalyzer(LanguageNames.CSharp)]
public sealed class MockUsageAnalyzer : DiagnosticAnalyzer
{
    private const string _mockName = "Doppelganger.Mock<T>";
    private const string _staticMockName = "Doppelganger.StaticMock<T>";
    private const string _staticClassMockName = "Doppelganger.StaticClassMock<TMembers>";
    private const string _httpClientMockName = "Doppelganger.HttpClientMock";
    private const string _argumentsName = "Doppelganger.Arguments";

    public override ImmutableArray<DiagnosticDescriptor> SupportedDiagnostics { get; } = [DoppelgangerDiagnostics.LambdaNotExpression, DoppelgangerDiagnostics.MatcherOutsideLambda, DoppelgangerDiagnostics.StaticClassAsTypeArgument];

    public override void Initialize(AnalysisContext context)
    {
        ArgumentGuard.ThrowIfNull(context, nameof(context));

        context.ConfigureGeneratedCodeAnalysis(GeneratedCodeAnalysisFlags.None);
        context.EnableConcurrentExecution();
        context.RegisterSyntaxNodeAction(Analyze, SyntaxKind.InvocationExpression);
        context.RegisterSyntaxNodeAction(AnalyzeStaticMockOfStaticClass, SyntaxKind.GenericName);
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

        if (invocation.Expression is not MemberAccessExpressionSyntax { Name.Identifier.ValueText: "Setup" or "Verify" or "SetupExtension" or "VerifyExtension" }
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

    // StaticMock<File>: a static class can't be a type argument, which the compiler reports without saying what to use
    // instead, the generated mock class
    private static void AnalyzeStaticMockOfStaticClass(SyntaxNodeAnalysisContext context)
    {
        var name = (GenericNameSyntax)context.Node;
        if (name.Identifier.ValueText != "StaticMock" || name.TypeArgumentList.Arguments.Count != 1)
        {
            return;
        }

        var argument = name.TypeArgumentList.Arguments[0];
        var model = context.SemanticModel;
        if (model.GetSymbolInfo(argument, context.CancellationToken).Symbol is not INamedTypeSymbol { IsStatic: true, TypeKind: TypeKind.Class } type)
        {
            return;
        }

        var info = model.GetSymbolInfo(name, context.CancellationToken);
        if (!(info.Symbol is null ? info.CandidateSymbols : [info.Symbol]).Any(static s => s is INamedTypeSymbol mock && mock.OriginalDefinition.ToDisplayString() == _staticMockName))
        {
            return;
        }

        context.ReportDiagnostic(Diagnostic.Create(DoppelgangerDiagnostics.StaticClassAsTypeArgument, argument.GetLocation(), type.Name));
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
                && t.Name is "IMockedMembers" or "IMockedExtensions" or "IStaticMembers" or "IStaticClassMembers" or "IHttpRequests" or "IPropertySetter" or "IIndexerSetter");

    private static bool IsFailedSetupOrVerify(SyntaxNodeAnalysisContext context, InvocationExpressionSyntax invocation)
    {
        var info = context.SemanticModel.GetSymbolInfo(invocation, context.CancellationToken);
        return info.Symbol is null && info.CandidateSymbols.OfType<IMethodSymbol>().Any(IsSetupOrVerifyMethod);
    }

    private static bool IsSetupOrVerifyMethod(IMethodSymbol method)
        => method.Name is "Setup" or "Verify" or "SetupExtension" or "VerifyExtension" && IsMock(GetMockType(method));

    // The type a method is called on: for Doppelganger.Isolation's SetupExtension and VerifyExtension, C# 14 extension
    // members of Mock<T>, the type their extension block extends
    private static INamedTypeSymbol? GetMockType(IMethodSymbol method) => method switch
    {
        { ContainingType: { IsExtension: true, ExtensionParameter.Type: INamedTypeSymbol receiver } } => receiver,
        { MethodKind: MethodKind.ReducedExtension, ReceiverType: INamedTypeSymbol receiver } => receiver,
        _ => method.ContainingType,
    };

    private static bool IsSetupOrVerify(SyntaxNodeAnalysisContext context, InvocationExpressionSyntax invocation, out IMethodSymbol method)
    {
        method = null!;
        if (context.SemanticModel.GetSymbolInfo(invocation, context.CancellationToken).Symbol is not IMethodSymbol symbol
            || !IsSetupOrVerifyMethod(symbol))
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
