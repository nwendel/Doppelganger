using System.Collections.Immutable;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.Diagnostics;
using Microsoft.CodeAnalysis.Operations;

namespace Doppelganger.Analyzers;

/// <summary>
/// Reports a static mock, <c>StaticMock&lt;T&gt;</c> or a generated static class mock such as <c>FileStaticMock</c>, that is
/// created without being disposed: not in a <c>using</c>, never disposed in the method that keeps it in a local, or
/// stored in a field of a class that isn't disposable. A mock handed on, returned or passed as an argument, is left to
/// the code it is handed to. Also reports a static mock created in an async method and kept beyond it, in a field or
/// returned: a mock is active in the async flow that created it, and an async method's flow ends when it returns.
/// </summary>
[DiagnosticAnalyzer(LanguageNames.CSharp)]
public sealed class StaticMockDisposeAnalyzer : DiagnosticAnalyzer
{
    private const string _staticMockName = "Doppelganger.StaticMock<T>";
    private const string _staticClassMockName = "Doppelganger.StaticClassMock<TMembers>";

    public override ImmutableArray<DiagnosticDescriptor> SupportedDiagnostics { get; } = [DoppelgangerDiagnostics.StaticMockNotDisposed, DoppelgangerDiagnostics.StaticMockInAsyncMethod];

    public override void Initialize(AnalysisContext context)
    {
        ArgumentGuard.ThrowIfNull(context, nameof(context));

        context.ConfigureGeneratedCodeAnalysis(GeneratedCodeAnalysisFlags.None);
        context.EnableConcurrentExecution();
        context.RegisterOperationAction(Analyze, OperationKind.ObjectCreation);
    }

    private static void Analyze(OperationAnalysisContext context)
    {
        var creation = (IObjectCreationOperation)context.Operation;
        if (!IsStaticMock(creation.Type))
        {
            return;
        }

        if (IsInAsyncFunction(creation, context.ContainingSymbol) && OutlivesFunction(creation))
        {
            context.ReportDiagnostic(Diagnostic.Create(DoppelgangerDiagnostics.StaticMockInAsyncMethod, creation.Syntax.GetLocation(), creation.Type!.Name));
        }
        else if (!IsDisposed(creation))
        {
            context.ReportDiagnostic(Diagnostic.Create(DoppelgangerDiagnostics.StaticMockNotDisposed, creation.Syntax.GetLocation(), creation.Type!.Name));
        }
    }

    // The nearest lambda, local function or method around the creation is async
    private static bool IsInAsyncFunction(IOperation operation, ISymbol containing)
    {
        for (var current = operation.Parent; current is not null; current = current.Parent)
        {
            switch (current)
            {
                case IAnonymousFunctionOperation lambda:
                    return lambda.Symbol.IsAsync;
                case ILocalFunctionOperation local:
                    return local.Symbol.IsAsync;
            }
        }

        return containing is IMethodSymbol { IsAsync: true };
    }

    // Stored in a field or property, or returned, directly or through a local
    private static bool OutlivesFunction(IObjectCreationOperation creation)
    {
        var operation = (IOperation)creation;
        while (operation.Parent is IConversionOperation or IParenthesizedOperation)
        {
            operation = operation.Parent;
        }

        if (operation.Parent is IReturnOperation or ISimpleAssignmentOperation { Target: IFieldReferenceOperation or IPropertyReferenceOperation })
        {
            return true;
        }

        if (operation.Parent is not IVariableInitializerOperation { Parent: IVariableDeclaratorOperation declarator })
        {
            return false;
        }

        var root = (IOperation)declarator;
        while (root.Parent is not null)
        {
            root = root.Parent;
        }

        return root.Descendants().OfType<ILocalReferenceOperation>()
            .Where(r => SymbolEqualityComparer.Default.Equals(r.Local, declarator.Symbol))
            .Select(static r =>
            {
                var parent = r.Parent;
                while (parent is IConversionOperation or IParenthesizedOperation)
                {
                    parent = parent.Parent;
                }

                return parent;
            })
            .Any(static p => p is IReturnOperation or ISimpleAssignmentOperation { Target: IFieldReferenceOperation or IPropertyReferenceOperation });
    }

    private static bool IsStaticMock(ITypeSymbol? type)
    {
        for (var current = type as INamedTypeSymbol; current is not null; current = current.BaseType)
        {
            if (current.OriginalDefinition.ToDisplayString() is _staticMockName or _staticClassMockName)
            {
                return true;
            }
        }

        return false;
    }

    // Whether what the creation flows into disposes it, or takes it over
    private static bool IsDisposed(IObjectCreationOperation creation)
    {
        var operation = (IOperation)creation;
        while (operation.Parent is IConversionOperation or IParenthesizedOperation)
        {
            operation = operation.Parent;
        }

        switch (operation.Parent)
        {
            // using (new StaticMock<DateTime>()) { ... }
            case IUsingOperation:
                return true;

            // Handed on: returned, passed as an argument, or part of a larger expression
            case IReturnOperation or IArgumentOperation or IAnonymousFunctionOperation:
                return true;

            // A field or property of a class that disposes what it holds: the test class's Dispose is trusted to
            case ISimpleAssignmentOperation { Target: IFieldReferenceOperation or IPropertyReferenceOperation } assignment:
                return IsDisposable(assignment.Target is IMemberReferenceOperation member ? member.Member.ContainingType : null);

            case IVariableInitializerOperation { Parent: IVariableDeclaratorOperation declarator }:
                return IsDisposedLocal(declarator);

            // A field or property initializer
            case IFieldInitializerOperation field:
                return IsDisposable(field.InitializedFields.FirstOrDefault()?.ContainingType);

            case IPropertyInitializerOperation property:
                return IsDisposable(property.InitializedProperties.FirstOrDefault()?.ContainingType);

            // new StaticMock<DateTime>(); as a statement, or anything else: never disposed
            default:
                return false;
        }
    }

    // using var mock = new ...; or a local the method disposes, hands on or stores
    private static bool IsDisposedLocal(IVariableDeclaratorOperation declarator)
    {
        if (declarator.Parent is IVariableDeclarationOperation { Parent: IUsingDeclarationOperation or IUsingOperation or IVariableDeclarationGroupOperation { Parent: IUsingDeclarationOperation or IUsingOperation } })
        {
            return true;
        }

        var root = (IOperation)declarator;
        while (root.Parent is not null)
        {
            root = root.Parent;
        }

        var local = declarator.Symbol;
        foreach (var reference in root.Descendants().OfType<ILocalReferenceOperation>().Where(r => SymbolEqualityComparer.Default.Equals(r.Local, local)))
        {
            var parent = reference.Parent;
            while (parent is IConversionOperation or IParenthesizedOperation)
            {
                parent = parent.Parent;
            }

            switch (parent)
            {
                case IInvocationOperation { TargetMethod.Name: "Dispose" or "DisposeAsync" } invocation when invocation.Instance is not null:
                case IUsingOperation:
                case IReturnOperation:
                case IArgumentOperation:
                case ISimpleAssignmentOperation { Target: IFieldReferenceOperation or IPropertyReferenceOperation }:
                    return true;
            }
        }

        return false;
    }

    // IDisposable or IAsyncDisposable, or a test framework's own cleanup, such as xUnit v2's IAsyncLifetime.DisposeAsync
    private static bool IsDisposable(INamedTypeSymbol? type)
        => type is not null
            && (type.AllInterfaces.Any(static i => i.ToDisplayString() is "System.IDisposable" or "System.IAsyncDisposable" or "Xunit.IAsyncLifetime")
                || type.GetMembers("Dispose").Concat(type.GetMembers("DisposeAsync")).Any(static m => m is IMethodSymbol { IsStatic: false }));
}
