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

        // Arguments.Any<int>(), or Any<int>() and Not(0) via using static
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

        if (invocation.ArgumentList.Arguments.FirstOrDefault()?.Expression is { } argument
            && argument is not LambdaExpressionSyntax { ExpressionBody: not null })
        {
            context.ReportDiagnostic(Diagnostic.Create(DoppelgangerDiagnostics.LambdaNotExpression, argument.GetLocation(), method.Name));
        }
    }

    // StaticMock<File>: the compiler error doesn't say to use the generated mock class instead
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

        // Already an error, and the lambda may not have bound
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

    // Must be a direct argument (or inside Arguments.Ref) for the interceptor to see it; elsewhere the placeholder
    // looks like a plain value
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

    // By name, since the type parameters grow as setups gain features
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

    // SetupExtension and VerifyExtension are C# 14 extension members, so use the extended type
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
