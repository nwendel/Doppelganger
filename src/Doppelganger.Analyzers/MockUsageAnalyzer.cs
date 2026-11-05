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
    private const string _httpClientMockName = "Doppelganger.HttpClientMock";
    private const string _argumentsName = "Doppelganger.Arguments";
    private const string _mockedMembersName = "Doppelganger.IMockedMembers<T>";

    // Simulacra.Isolation, which Doppelganger.Isolation packs; the generators look for the same type
    private const string _isolationHooksName = "Simulacra.Isolation.SimulacrumHooks";

    public override ImmutableArray<DiagnosticDescriptor> SupportedDiagnostics { get; } = [DoppelgangerDiagnostics.LambdaNotExpression, DoppelgangerDiagnostics.MatcherOutsideLambda, DoppelgangerDiagnostics.NotOverridable];

    public override void Initialize(AnalysisContext context)
    {
        ArgumentGuard.ThrowIfNull(context, nameof(context));

        context.ConfigureGeneratedCodeAnalysis(GeneratedCodeAnalysisFlags.None);
        context.EnableConcurrentExecution();
        context.RegisterSyntaxNodeAction(Analyze, SyntaxKind.InvocationExpression);
        context.RegisterSyntaxNodeAction(AnalyzeMemberAccess, SyntaxKind.SimpleMemberAccessExpression);
    }

    // A class mock has no setup member for a member it can't override, so the call doesn't compile. Without
    // Doppelganger.Isolation that is a non-virtual or sealed member, which the error alone doesn't explain
    private static void AnalyzeMemberAccess(SyntaxNodeAnalysisContext context)
    {
        var access = (MemberAccessExpressionSyntax)context.Node;
        if (context.SemanticModel.GetSymbolInfo(access, context.CancellationToken) is not { Symbol: null, CandidateSymbols.IsEmpty: true }
            || context.SemanticModel.GetTypeInfo(access.Expression, context.CancellationToken).Type is not INamedTypeSymbol { TypeArguments.Length: 1 } receiver
            || receiver.TypeArguments[0] is not INamedTypeSymbol { TypeKind: TypeKind.Class } mocked
            || receiver.OriginalDefinition.ToDisplayString() != _mockedMembersName
            || context.Compilation.GetTypeByMetadataName(_isolationHooksName) is not null)
        {
            return;
        }

        var name = access.Name.Identifier.ValueText;
        var member = GetHierarchy(mocked)
            .SelectMany(t => t.GetMembers())
            .FirstOrDefault(m => !m.IsStatic
                && m.DeclaredAccessibility is Accessibility.Public or Accessibility.Internal or Accessibility.ProtectedOrInternal
                && (name == "Indexer" ? m is IPropertySymbol { IsIndexer: true } : m.Name == name && m is IMethodSymbol { MethodKind: MethodKind.Ordinary } or IPropertySymbol or IEventSymbol));

        var reason = member switch
        {
            null => null,
            _ when mocked.IsSealed => $"a member of the sealed class '{mocked.Name}'",
            { IsSealed: true } => "sealed",
            { IsVirtual: false, IsAbstract: false, IsOverride: false } => "not virtual",
            _ => null,
        };

        if (reason is not null)
        {
            context.ReportDiagnostic(Diagnostic.Create(DoppelgangerDiagnostics.NotOverridable, access.Name.GetLocation(), name, reason));
        }
    }

    private static IEnumerable<INamedTypeSymbol> GetHierarchy(INamedTypeSymbol type)
    {
        for (INamedTypeSymbol? current = type; current is { SpecialType: not SpecialType.System_Object }; current = current.BaseType)
        {
            yield return current;
        }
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
                && t.Name is "IMockedMembers" or "IHttpRequests" or "IPropertySetter" or "IIndexerSetter");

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

    // Mock<T>, and HttpClientMock from Doppelganger.HttpClient, whose lambdas work the same way
    private static bool IsMock(INamedTypeSymbol? type)
        => type?.OriginalDefinition.ToDisplayString() is _mockName or _httpClientMockName;
}
