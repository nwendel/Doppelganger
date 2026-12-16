using System.Collections.Immutable;
using System.Text;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace Doppelganger.Generators;

// Tells the runtime which arguments of a setup member call are matchers. Matchers return placeholders, so otherwise a
// plain 0 can't be told from Any<int>().
internal static class InterceptorEmitter
{
    public const string Namespace = "Doppelganger.Interceptors";

    private static readonly SymbolDisplayFormat _format = SymbolDisplayFormat.FullyQualifiedFormat
        .AddMiscellaneousOptions(SymbolDisplayMiscellaneousOptions.IncludeNullableReferenceTypeModifier);

    public static bool IsCandidate(SyntaxNode node)
        => node is InvocationExpressionSyntax { Expression: MemberAccessExpressionSyntax } invocation
            && invocation.Ancestors().Any(static a => a is LambdaExpressionSyntax);

    // The setup members aren't generated yet in this compilation, so bind on the mocked interface, whose members they
    // mirror
    public static InterceptorModel? GetInterceptor(GeneratorSyntaxContext context, CancellationToken cancellationToken)
    {
        var invocation = (InvocationExpressionSyntax)context.Node;
        var access = (MemberAccessExpressionSyntax)invocation.Expression;
        var model = context.SemanticModel;
        if (StaticMembersEmitter.FindMockClass(model, access.Expression, cancellationToken) is { } staticClass)
        {
            return GetStaticInterceptor(model, invocation, access, staticClass, $"{StaticMembersEmitter.GetMockClassName(staticClass)}.Members", cancellationToken);
        }

        if (model.GetTypeInfo(access.Expression, cancellationToken).Type is INamedTypeSymbol { TypeArguments: [INamedTypeSymbol staticType] } staticReceiver
            && staticReceiver.OriginalDefinition.ToDisplayString() == StaticMembersEmitter.ReceiverName)
        {
            return GetStaticInterceptor(model, invocation, access, staticType, $"global::Doppelganger.IMockedStatics<{staticType.ToDisplayString(_format)}>", cancellationToken);
        }

        if (StaticExtensionMembersEmitter.FindReceiver(model, access.Expression, cancellationToken) is { } staticExtensions)
        {
            return GetStaticExtensionInterceptor(model, invocation, access, staticExtensions.Extended, $"global::Doppelganger.IMockedStaticExtensions<{staticExtensions.Receiver}>", cancellationToken);
        }

        if (model.GetTypeInfo(access.Expression, cancellationToken).Type is not INamedTypeSymbol { TypeArguments: [INamedTypeSymbol { TypeKind: TypeKind.Interface or TypeKind.Delegate or TypeKind.Class } mocked] } receiver
            || receiver.OriginalDefinition.ToDisplayString() != "Doppelganger.IMockedMembers<T>"
            || model.GetSymbolInfo(invocation, cancellationToken).Symbol is not null)
        {
            return null;
        }

        var target = Bind(model, invocation, access, mocked);
        if (target is null || target.ContainingType is not { } declaring)
        {
            return null;
        }

        // An interface constructed with type parameters gets its definition's members as a generic extension block, so
        // the interceptor is generic the same way: interface type parameters first, then the method's
        // A class has its base classes' members on its own receiver, and none in generic code
        if (mocked.TypeKind == TypeKind.Class)
        {
            if (ContainsTypeParameter(mocked))
            {
                return null;
            }

            declaring = mocked;
        }

        var generic = ContainsTypeParameter(declaring);
        if (generic && declaring.ContainingType is { } containing && ContainsTypeParameter(containing))
        {
            return null;
        }

        var receiverInterface = generic ? declaring.OriginalDefinition : declaring;
        var member = generic ? target.OriginalDefinition : target;
        if (MembersEmitter.GetSetupType(receiverInterface, member, model.Compilation) is not { } setupType
            || model.GetInterceptableLocation(invocation, cancellationToken) is not { } location)
        {
            return null;
        }

        var positions = GetMatcherPositions(model, invocation, GetParameters(target), cancellationToken);
        if (positions is null)
        {
            return null;
        }

        var parameters = GetParameters(member);
        var method = member as IMethodSymbol;
        var definition = method?.ConstructedFrom;
        var methodTypeParameters = definition?.TypeParameters ?? [];
        var allTypeParameters = (generic ? receiverInterface.TypeParameters : []).Concat(methodTypeParameters).ToList();
        var typeParameters = allTypeParameters.Count > 0 ? $"<{string.Join(", ", allTypeParameters.Select(static t => t.Name))}>" : string.Empty;
        var callTypeArguments = methodTypeParameters.Length > 0 ? $"<{string.Join(", ", methodTypeParameters.Select(static t => t.Name))}>" : string.Empty;
        var declarations = FormatDeclarations(parameters);
        var arguments = FormatArguments(parameters);
        var name = method is null ? "Indexer" : Escape(method.Name);

        var signature = $"{setupType} {{0}}{typeParameters}(this global::Doppelganger.IMockedMembers<{receiverInterface.ToDisplayString(_format)}> __members{declarations}){MembersEmitter.FormatConstraints(allTypeParameters)}";

        // A generic method of a generic extension block can't take only its own type arguments, so call it in static
        // form
        var call = generic && methodTypeParameters.Length > 0
            ? $"global::Doppelganger.{MembersEmitter.GetClassName(receiverInterface)}.{name}{typeParameters}(__members{(arguments.Length > 0 ? ", " + arguments : string.Empty)})"
            : $"__members.{name}{callTypeArguments}({arguments})";
        return new InterceptorModel(location.GetInterceptsLocationAttributeSyntax(), signature, call, positions);
    }

    // Bound as a call of the static on the type itself
    private static InterceptorModel? GetStaticInterceptor(SemanticModel model, InvocationExpressionSyntax invocation, MemberAccessExpressionSyntax access, INamedTypeSymbol type, string receiver, CancellationToken cancellationToken)
    {
        if (ContainsTypeParameter(type) || model.GetSymbolInfo(invocation, cancellationToken).Symbol is not null)
        {
            return null;
        }

        var typeName = type.ToDisplayString(SymbolDisplayFormat.FullyQualifiedFormat);
        var expression = SyntaxFactory.InvocationExpression(
            SyntaxFactory.MemberAccessExpression(SyntaxKind.SimpleMemberAccessExpression, SyntaxFactory.ParseExpression(typeName), access.Name),
            invocation.ArgumentList);

        // A generic static binds as an instantiation; the setup member and the interceptor are generic like it
        if (model.GetSpeculativeSymbolInfo(invocation.SpanStart, expression, SpeculativeBindingOption.BindAsExpression).Symbol is not IMethodSymbol { IsStatic: true, MethodKind: MethodKind.Ordinary } bound
            || bound.ConstructedFrom is not { } method
            || StaticMembersEmitter.GetSetupType(type, method, model.Compilation) is not { } setupType
            || model.GetInterceptableLocation(invocation, cancellationToken) is not { } location
            || GetMatcherPositions(model, invocation, method.Parameters, cancellationToken) is not { } positions)
        {
            return null;
        }

        var typeParameters = method.TypeParameters.Length > 0 ? $"<{string.Join(", ", method.TypeParameters.Select(static t => t.Name))}>" : string.Empty;
        var signature = $"{setupType} {{0}}{typeParameters}(this {receiver} __members{FormatDeclarations(method.Parameters)}){MembersEmitter.FormatConstraints(method.TypeParameters)}";
        return new InterceptorModel(location.GetInterceptsLocationAttributeSyntax(), signature, $"__members.{Escape(method.Name)}{typeParameters}({FormatArguments(method.Parameters)})", positions);
    }

    // Bound as a call of the implementation on each class that declares a static extension of that name for the type:
    // without a using, the call on the type itself wouldn't bind
    private static InterceptorModel? GetStaticExtensionInterceptor(SemanticModel model, InvocationExpressionSyntax invocation, MemberAccessExpressionSyntax access, INamedTypeSymbol extended, string receiver, CancellationToken cancellationToken)
    {
        var name = access.Name.Identifier.ValueText;
        if (model.GetSymbolInfo(invocation, cancellationToken).Symbol is not null
            || StaticExtensionMembersEmitter.GetSet(extended, model.Compilation) is not { } set)
        {
            return null;
        }

        var entries = set.Entries.Concat(set.Duplicates.SelectMany(static g => g.Candidates)).Where(e => !e.IsProperty && e.Name == name).ToList();
        var found = new List<(StaticExtensionMembersEmitter.StaticEntry Entry, IMethodSymbol Method)>();
        foreach (var declaring in entries.Select(static e => e.QualifiedClass).Distinct(StringComparer.Ordinal))
        {
            var expression = SyntaxFactory.InvocationExpression(
                SyntaxFactory.MemberAccessExpression(SyntaxKind.SimpleMemberAccessExpression, SyntaxFactory.ParseExpression(declaring), access.Name),
                invocation.ArgumentList);
            if (model.GetSpeculativeSymbolInfo(invocation.SpanStart, expression, SpeculativeBindingOption.BindAsExpression).Symbol is IMethodSymbol { IsStatic: true, MethodKind: MethodKind.Ordinary } method
                && entries.FirstOrDefault(e => e.QualifiedClass == declaring && e.Signature == ExtensionIndex.FormatSignature(method.Parameters)) is { } entry)
            {
                found.Add((entry, method));
            }
        }

        // Duplicates bind alike; overloads that bind in different classes would be ambiguous
        if (found.Count == 0
            || found.Select(static f => f.Entry.SetupType).Distinct(StringComparer.Ordinal).Count() != 1
            || model.GetInterceptableLocation(invocation, cancellationToken) is not { } location
            || GetMatcherPositions(model, invocation, found[0].Method.Parameters, cancellationToken) is not { } positions)
        {
            return null;
        }

        var parameters = found[0].Method.Parameters;
        var signature = $"{found[0].Entry.SetupType} {{0}}(this {receiver} __members{FormatDeclarations(parameters)})";
        return new InterceptorModel(location.GetInterceptsLocationAttributeSyntax(), signature, $"__members.{Escape(name)}({FormatArguments(parameters)})", positions);
    }

    public static string Emit(IEnumerable<InterceptorModel> interceptors)
    {
        var text = new StringBuilder()
            .AppendLine("// <auto-generated/>")
            .AppendLine("#pragma warning disable")
            .AppendLine("#nullable enable")
            .AppendLine()
            .AppendLine("namespace System.Runtime.CompilerServices")
            .AppendLine("{")
            .AppendLine("    [global::System.AttributeUsage(global::System.AttributeTargets.Method, AllowMultiple = true)]")
            .AppendLine("    file sealed class InterceptsLocationAttribute(int version, string data) : global::System.Attribute")
            .AppendLine("    {")
            .AppendLine("    }")
            .AppendLine("}")
            .AppendLine()
            .AppendLine($"namespace {Namespace}")
            .AppendLine("{")
            .AppendLine("    /// <summary>Tells the runtime which arguments of setup member calls are matchers.</summary>")
            .AppendLine("    file static class MatcherPositionInterceptors")
            .AppendLine("    {");

        var index = 0;
        foreach (var group in interceptors.GroupBy(static i => (i.Signature, i.Call, i.Positions)).OrderBy(static g => g.Key.Signature, StringComparer.Ordinal).ThenBy(static g => g.Key.Positions, StringComparer.Ordinal))
        {
            if (index > 0)
            {
                text.AppendLine();
            }

            foreach (var attribute in group.Select(static i => i.Attribute).OrderBy(static a => a, StringComparer.Ordinal))
            {
                text.AppendLine($"        {attribute}");
            }

            text.AppendLine($"        public static {group.Key.Signature.Replace("{0}", $"Intercept{index++}")}")
                .AppendLine("        {")
                .AppendLine($"            global::Doppelganger.Generated.MockSupport.MatcherPositions(\"{group.Key.Positions}\");")
                .AppendLine($"            return {group.Key.Call};")
                .AppendLine("        }");
        }

        return text.AppendLine("    }").AppendLine("}").ToString();
    }

    // After the receiver
    private static string FormatDeclarations(ImmutableArray<IParameterSymbol> parameters)
        => string.Concat(parameters.Select(static p => $", {(p.IsParams ? "params " : string.Empty)}{MembersEmitter.FormatRefKind(p.RefKind)}{(p.Type is IDynamicTypeSymbol ? "object" : p.Type.ToDisplayString(_format))} {Escape(p.Name)}"));

    // ref readonly is passed like in
    private static string FormatArguments(ImmutableArray<IParameterSymbol> parameters)
        => string.Join(", ", parameters.Select(static p => MembersEmitter.FormatRefKind(p.RefKind).Replace("ref readonly ", "in ") + Escape(p.Name)));

    private static ISymbol? Bind(SemanticModel model, InvocationExpressionSyntax invocation, MemberAccessExpressionSyntax access, INamedTypeSymbol mocked)
    {
        var receiver = SyntaxFactory.ParseExpression($"default({mocked.ToDisplayString(SymbolDisplayFormat.FullyQualifiedFormat)})!");
        ExpressionSyntax expression = access.Name.Identifier.ValueText == "Indexer" && !mocked.GetMembers("Indexer").Any() && !mocked.AllInterfaces.Any(static i => i.GetMembers("Indexer").Any())
            ? SyntaxFactory.ElementAccessExpression(receiver, SyntaxFactory.BracketedArgumentList(invocation.ArgumentList.Arguments))
            : SyntaxFactory.InvocationExpression(SyntaxFactory.MemberAccessExpression(SyntaxKind.SimpleMemberAccessExpression, receiver, access.Name), invocation.ArgumentList);

        return model.GetSpeculativeSymbolInfo(invocation.SpanStart, expression, SpeculativeBindingOption.BindAsExpression).Symbol switch
        {
            IMethodSymbol { MethodKind: MethodKind.Ordinary or MethodKind.DelegateInvoke } method => method,
            IPropertySymbol { IsIndexer: true } indexer => indexer,
            _ => null,
        };
    }

    // out arguments are left out; the runtime finds their matchers by variable
    private static ImmutableArray<IParameterSymbol> GetParameters(ISymbol member) => member switch
    {
        IMethodSymbol method => method.ConstructedFrom.Parameters,
        IPropertySymbol indexer => indexer.Parameters,
        _ => [],
    };

    private static string? GetMatcherPositions(SemanticModel model, InvocationExpressionSyntax invocation, IReadOnlyList<IParameterSymbol> parameters, CancellationToken cancellationToken)
    {
        var arguments = invocation.ArgumentList.Arguments;
        var paramsIndex = parameters.Count > 0 && parameters[parameters.Count - 1].IsParams ? parameters.Count - 1 : -1;

        var expanded = paramsIndex >= 0 && arguments.All(static a => a.NameColon is null) && IsExpanded(model, arguments, parameters[paramsIndex], paramsIndex, cancellationToken);

        var positions = new List<string>();
        for (var i = 0; i < arguments.Count; i++)
        {
            var argument = arguments[i];
            if (argument.RefKindKeyword.IsKind(SyntaxKind.OutKeyword) || !IsMatcher(model, argument.Expression, cancellationToken))
            {
                continue;
            }

            int parameter;
            if (argument.NameColon is { } name)
            {
                parameter = parameters.Select(static p => p.Name).ToList().IndexOf(name.Name.Identifier.ValueText);
            }
            else
            {
                // Unnamed arguments are positional, also after a named one (which must be in position too)
                parameter = i < parameters.Count || paramsIndex >= 0 ? Math.Min(i, parameters.Count - 1) : -1;
            }

            if (parameter < 0)
            {
                return null;
            }

            positions.Add(expanded && parameter >= paramsIndex
                ? $"{paramsIndex}.{(i - paramsIndex).ToString(System.Globalization.CultureInfo.InvariantCulture)}"
                : parameter.ToString(System.Globalization.CultureInfo.InvariantCulture));
        }

        return string.Join(";", positions);
    }

    // Expanded unless a single argument converts to the params collection, as in a real call
    private static bool IsExpanded(SemanticModel model, SeparatedSyntaxList<ArgumentSyntax> arguments, IParameterSymbol parameter, int index, CancellationToken cancellationToken)
    {
        if (arguments.Count != index + 1)
        {
            return arguments.Count > index;
        }

        var expression = arguments[index].Expression;
        if (expression.IsKind(SyntaxKind.NullLiteralExpression) || expression.IsKind(SyntaxKind.DefaultLiteralExpression))
        {
            return false;
        }

        return model.GetTypeInfo(expression, cancellationToken).Type is not { } type
            || !model.Compilation.ClassifyConversion(type, parameter.Type).IsImplicit;
    }

    // By symbol, so bare calls through using static are recognized too
    private static bool IsMatcher(SemanticModel model, ExpressionSyntax expression, CancellationToken cancellationToken)
    {
        while (expression is ParenthesizedExpressionSyntax or PostfixUnaryExpressionSyntax { RawKind: (int)SyntaxKind.SuppressNullableWarningExpression })
        {
            expression = expression is ParenthesizedExpressionSyntax parenthesized ? parenthesized.Expression : ((PostfixUnaryExpressionSyntax)expression).Operand;
        }

        if (expression is not InvocationExpressionSyntax call
            || model.GetSymbolInfo(call, cancellationToken).Symbol is not IMethodSymbol { ContainingType: { } type } method
            || type.ToDisplayString() != "Doppelganger.Arguments")
        {
            return false;
        }

        return method.Name switch
        {
            "Any" or "Not" or "Out" => true,
            "Ref" => call.ArgumentList.Arguments.Count == 1 && IsMatcher(model, call.ArgumentList.Arguments[0].Expression, cancellationToken),
            _ => false,
        };
    }

    private static bool ContainsTypeParameter(ITypeSymbol type) => type switch
    {
        ITypeParameterSymbol => true,
        IArrayTypeSymbol array => ContainsTypeParameter(array.ElementType),
        INamedTypeSymbol named => named.TypeArguments.Any(ContainsTypeParameter) || (named.ContainingType is { } containing && ContainsTypeParameter(containing)),
        _ => false,
    };

    private static string Escape(string name) => SyntaxFacts.GetKeywordKind(name) != SyntaxKind.None ? "@" + name : name;
}
