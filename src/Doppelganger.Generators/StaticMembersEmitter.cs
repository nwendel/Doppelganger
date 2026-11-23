using System.Text;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace Doppelganger.Generators;

/// <summary>
/// Emits the static members of a type used as <c>StaticMock&lt;T&gt;</c>, as C# 14 extension members on
/// <c>IStaticMembers&lt;T&gt;</c>, with the same parameters and setup types as <see cref="MembersEmitter"/> gives instance
/// members. Also emits the registration of the statics that Setup and Verify lambdas name, which a static mock records
/// from its creation. The text is in <c>Templates/StaticMembers.scriban</c>.
/// </summary>
internal static class StaticMembersEmitter
{
    public const string ReceiverName = "Doppelganger.IStaticMembers<T>";

    public static GeneratedSource Emit(INamedTypeSymbol type, Compilation compilation)
        => Emit(type, GetClassName(type), mockClass: false, compilation);

    /// <summary>
    /// Emits the mock class <paramref name="name"/> for the static class <paramref name="type"/>, declared with
    /// <c>[assembly: StaticMock(typeof(...))]</c>: a <c>StaticClassMock</c> whose nested <c>Members</c> class holds the
    /// setup members.
    /// </summary>
    public static GeneratedSource EmitMockClass(INamedTypeSymbol type, string name, Compilation compilation)
        => Emit(type, name, mockClass: true, compilation);

    private static GeneratedSource Emit(INamedTypeSymbol type, string className, bool mockClass, Compilation compilation)
    {
        var typeName = type.ToDisplayString(MembersEmitter.Format);
        var members = new List<object>();
        foreach (var member in GetSupportedMembers(type, compilation))
        {
            // The members class can't have a member named like itself
            if (mockClass && member.Name == "Members")
            {
                continue;
            }

            members.Add(member switch
            {
                IMethodSymbol method => GetMethod(type, method),
                _ => GetProperty(type, (IPropertySymbol)member, compilation),
            });
        }

        var model = new StaticMembersModel(className, MembersEmitter.EscapeXml(type.ToDisplayString()), typeName, members, mockClass);
        return new GeneratedSource($"{className}.g.cs", Templates.Templates.Render("StaticMembers", model));
    }

    /// <summary>
    /// The declaration of the generated mock class whose <c>Setup</c> or <c>Verify</c> lambda has
    /// <paramref name="receiver"/> as its parameter, or null. The generated class isn't part of the compilation the
    /// generator sees, so the lambda is unbound: the mock is found by the name of its (error) type, such as
    /// <c>FileMock</c> in <c>var file = new FileMock(); file.Setup(s =&gt; s.ReadAllText(...))</c>.
    /// </summary>
    internal static SourceGeneration.StaticClassMock? FindMockClass(SemanticModel model, ExpressionSyntax receiver, CancellationToken cancellationToken)
    {
        if (receiver is not IdentifierNameSyntax identifier)
        {
            return null;
        }

        var name = identifier.Identifier.ValueText;
        var lambda = identifier.Ancestors().OfType<LambdaExpressionSyntax>().FirstOrDefault(l => l switch
        {
            SimpleLambdaExpressionSyntax simple => simple.Parameter.Identifier.ValueText == name,
            ParenthesizedLambdaExpressionSyntax parenthesized => parenthesized.ParameterList.Parameters.Count == 1 && parenthesized.ParameterList.Parameters[0].Identifier.ValueText == name,
            _ => false,
        });

        if (lambda?.Parent is not ArgumentSyntax { Parent: ArgumentListSyntax { Parent: InvocationExpressionSyntax { Expression: MemberAccessExpressionSyntax { Name.Identifier.ValueText: "Setup" or "Verify" } call } } }
            || model.GetTypeInfo(call.Expression, cancellationToken).Type is not { TypeKind: TypeKind.Error } mock)
        {
            return null;
        }

        return SourceGeneration.StaticClassMocks.Find(model.Compilation, mock.Name);
    }

    /// <summary>
    /// The type a generated setup member of <paramref name="type"/> returns for the static method
    /// <paramref name="method"/>, or null when it gets none. Interceptors of setup member calls declare the same type.
    /// </summary>
    internal static string? GetSetupType(INamedTypeSymbol type, IMethodSymbol method, Compilation compilation)
    {
        if (!GetSupportedMembers(type, compilation).Any(m => SymbolEqualityComparer.Default.Equals(m, method)))
        {
            return null;
        }

        var (_, result) = MembersEmitter.GetResult(method.ReturnType, method.ReturnsVoid);
        var callback = MembersEmitter.GetCallback([], type, [], method, string.Empty, result);
        return result is null ? $"global::Doppelganger.IVoidSetup<{callback}>" : $"global::Doppelganger.ISetup<{result}, {callback}>";
    }

    /// <summary>
    /// The registration of the static members named in Setup and Verify lambdas, by type: a module initializer.
    /// </summary>
    public static string EmitRegistration(IEnumerable<(string Type, string Name)> named)
    {
        var text = new StringBuilder()
            .AppendLine("// <auto-generated/>")
            .AppendLine("#pragma warning disable")
            .AppendLine("#nullable enable")
            .AppendLine()
            .AppendLine("namespace Doppelganger")
            .AppendLine("{")
            .AppendLine("    /// <summary>Tells static mocks which statics the Setup and Verify lambdas of this assembly name.</summary>")
            .AppendLine("    file static class StaticMockRegistration")
            .AppendLine("    {")
            .AppendLine("        [global::System.Runtime.CompilerServices.ModuleInitializer]")
            .AppendLine("        internal static void Register()")
            .AppendLine("        {");

        foreach (var group in named.GroupBy(static n => n.Type).OrderBy(static g => g.Key, StringComparer.Ordinal))
        {
            var names = string.Join(", ", group.Select(static n => n.Name).Distinct().OrderBy(static n => n, StringComparer.Ordinal).Select(static n => $"\"{n}\""));
            text.AppendLine($"            global::Doppelganger.Generated.StaticMockSupport.Register(typeof({group.Key}), {names});");
        }

        return text.AppendLine("        }").AppendLine("    }").AppendLine("}").ToString();
    }

    /// <summary>
    /// The static members that get a setup member: methods and properties the test can call, that the profiler can
    /// intercept. Generic methods and by-reference parameters wait until the profiler handles them, and a type's own
    /// statics are mocked, not those it inherits.
    /// </summary>
    internal static IEnumerable<ISymbol> GetSupportedMembers(INamedTypeSymbol type, Compilation compilation)
    {
        if (type.IsGenericType || type.TypeKind is not (TypeKind.Class or TypeKind.Struct or TypeKind.Interface))
        {
            yield break;
        }

        var within = compilation.Assembly;
        foreach (var member in type.GetMembers())
        {
            if (!member.IsStatic || member.IsAbstract || member.IsVirtual || IsObsoleteError(member))
            {
                continue;
            }

            switch (member)
            {
                case IMethodSymbol { MethodKind: MethodKind.Ordinary, IsGenericMethod: false } method
                    when compilation.IsSymbolAccessibleWithin(method, within)
                        && method.Parameters.Length < 16
                        && method.Parameters.All(static p => p.RefKind == RefKind.None)
                        && SourceGeneration.Signatures.IsSupported(method):
                    yield return method;
                    break;
                case IPropertySymbol { IsIndexer: false } property
                    when SourceGeneration.Signatures.IsSupported(property)
                        && GetAccessors(property, within, compilation) is not (false, false):
                    yield return property;
                    break;
            }
        }
    }

    // System_DateTimeStaticMembers for DateTime
    internal static string GetClassName(INamedTypeSymbol type)
    {
        var name = MembersEmitter.GetClassName(type);
        return name.Substring(0, name.Length - "MockMembers".Length) + "StaticMembers";
    }

    private static MethodModel GetMethod(INamedTypeSymbol type, IMethodSymbol method)
    {
        var (kind, result) = MembersEmitter.GetResult(method.ReturnType, method.ReturnsVoid);
        return new MethodModel(
            MembersEmitter.Escape(method.Name),
            $"{type.Name}.{method.Name}",
            string.Empty,
            MembersEmitter.GetParameters(method.Parameters),
            string.Empty,
            result,
            MembersEmitter.GetCallback([], type, [], method, string.Empty, result),
            kind,
            MembersEmitter.IsOblivious(method.Parameters, method.ReturnsVoid ? null : method.ReturnType));
    }

    private static PropertyModel GetProperty(INamedTypeSymbol type, IPropertySymbol property, Compilation compilation)
    {
        var (canGet, canSet) = GetAccessors(property, compilation.Assembly, compilation);
        return new("property", MembersEmitter.Escape(property.Name), $"{type.Name}.{property.Name}", property.Type.ToDisplayString(MembersEmitter.Format), canGet, canSet, [], MembersEmitter.IsOblivious([], property.Type));
    }

    private static (bool CanGet, bool CanSet) GetAccessors(IPropertySymbol property, IAssemblySymbol within, Compilation compilation)
        => (
            property.GetMethod is { } getter && compilation.IsSymbolAccessibleWithin(getter, within),
            property.SetMethod is { IsInitOnly: false } setter && compilation.IsSymbolAccessibleWithin(setter, within));

    // A call to a member marked [Obsolete(..., true)] doesn't compile, even with warnings off
    private static bool IsObsoleteError(ISymbol member)
        => member.GetAttributes().Any(static a => a.AttributeClass?.ToDisplayString() == "System.ObsoleteAttribute"
            && a.ConstructorArguments.Length == 2 && a.ConstructorArguments[1].Value is true);
}
