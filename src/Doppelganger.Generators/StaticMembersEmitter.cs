using System.Collections.Immutable;
using System.Text;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace Doppelganger.Generators;

// Static members of StaticMock<T> types go on IMockedStatics<T> as C# 14 extension members; a static class's go on its
// generated mock class. Also emits the mock classes and the registration of statics named in lambdas.
internal static class StaticMembersEmitter
{
    public const string ReceiverName = "Doppelganger.IMockedStatics<T>";

    private static readonly SymbolCache<ImmutableArray<ISymbol>> _supportedMembers = new();

    public static SourceModel GetSource(INamedTypeSymbol type, Compilation compilation)
    {
        var className = GetClassName(type);
        return new SourceModel($"{className}.g.cs", "StaticMembers", GetModel(type, "Doppelganger", className, mockClass: false, compilation));
    }

    // Where the delegates of a type's by-reference statics are nested: the class with its setup members
    private static string GetContainer(INamedTypeSymbol type)
        => type.IsStatic ? $"{GetMockClassName(type)}.Members" : $"global::Doppelganger.{GetClassName(type)}";

    // Tells apart the delegates of overloads that both have by-reference parameters
    private static string GetSuffix(INamedTypeSymbol type, IMethodSymbol method, Compilation compilation)
    {
        if (!MembersEmitter.HasByReference(method.Parameters))
        {
            return string.Empty;
        }

        var overloads = GetSupportedMembers(type, compilation).OfType<IMethodSymbol>().Where(m => m.Name == method.Name && MembersEmitter.HasByReference(m.Parameters)).ToList();
        return overloads.Count > 1 ? overloads.FindIndex(m => SymbolEqualityComparer.Default.Equals(m, method)).ToString(System.Globalization.CultureInfo.InvariantCulture) : string.Empty;
    }

    // e.g. FileStaticMock for File, with an empty nested Members class
    public static string EmitMockClasses(IReadOnlyList<StaticClassInfo> classes)
        => Templates.Templates.Render("StaticClassMocks", new StaticClassMocksModel(classes));

    // The part of the nested Members class that holds the setup members
    public static SourceModel GetMockClassMembersSource(INamedTypeSymbol type, Compilation compilation)
    {
        var info = StaticClassInfo.From(type);

        // Dots kept so A_B.C and A.B_C don't share a hint name
        return new SourceModel($"{info.FullMockName}.Members.g.cs", "StaticMembers", GetModel(type, info.Namespace, info.MockName, mockClass: true, compilation));
    }

    // e.g. global::System.IO.FileStaticMock
    public static string GetMockClassName(INamedTypeSymbol type) => "global::" + StaticClassInfo.From(type).FullMockName;

    private static StaticMembersModel GetModel(INamedTypeSymbol type, string @namespace, string className, bool mockClass, Compilation compilation)
    {
        var typeName = type.ToDisplayString(MembersEmitter.Format);
        var members = new EquatableList<object>();
        var callbacks = new EquatableList<CallbackModel>();
        foreach (var member in GetSupportedMembers(type, compilation))
        {
            // A nested class can't have a member with its own name
            if (mockClass && member.Name == "Members")
            {
                continue;
            }

            members.Add(member switch
            {
                IMethodSymbol method => GetMethod(callbacks, type, method, compilation),
                _ => GetProperty(type, (IPropertySymbol)member, compilation),
            });
        }

        return new StaticMembersModel(@namespace, className, MembersEmitter.EscapeXml(type.ToDisplayString()), typeName, members, callbacks, mockClass);
    }

    // The generated class isn't in the compilation the generator sees, so the lambda is unbound. Find the class by the
    // (error) type name, e.g. FileStaticMock in new FileStaticMock().Setup(s => ...). With extension, the lambda is one
    // of SetupExtension or VerifyExtension instead.
    internal static INamedTypeSymbol? FindMockClass(SemanticModel model, ExpressionSyntax receiver, CancellationToken cancellationToken, bool extension = false)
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

        if (lambda?.Parent is not ArgumentSyntax { Parent: ArgumentListSyntax { Parent: InvocationExpressionSyntax { Expression: MemberAccessExpressionSyntax call } } }
            || (extension ? call.Name.Identifier.ValueText is not ("SetupExtension" or "VerifyExtension") : call.Name.Identifier.ValueText is not ("Setup" or "Verify"))
            || model.GetTypeInfo(call.Expression, cancellationToken).Type is not { TypeKind: TypeKind.Error } mock)
        {
            return null;
        }

        return StaticClassMocks.Resolve(model, call.SpanStart, mock.Name, mock.ContainingNamespace);
    }

    // Interceptors declare the same type
    internal static string? GetSetupType(INamedTypeSymbol type, IMethodSymbol method, Compilation compilation)
    {
        if (!GetSupportedMembers(type, compilation).Any(m => SymbolEqualityComparer.Default.Equals(m, method)))
        {
            return null;
        }

        var (_, result) = MembersEmitter.GetResult(method.ReturnType, method.ReturnsVoid);
        var callback = MembersEmitter.GetCallback([], GetContainer(type), [], method, GetSuffix(type, method, compilation), result);
        return result is null ? $"global::Doppelganger.IVoidSetup<{callback}>" : $"global::Doppelganger.ISetup<{result}, {callback}>";
    }

    // A module initializer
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

    // Callable and interceptable, generic methods included. Only the type's own statics, not inherited ones. Cached
    // since lambdas look them up many times.
    internal static ImmutableArray<ISymbol> GetSupportedMembers(INamedTypeSymbol type, Compilation compilation)
        => _supportedMembers.Get(type, compilation, static (t, c) => HasSupportedMembers(t) ? [.. t.GetMembers().Where(m => IsSupported(m, c))] : []);

    internal static bool HasSupportedMember(INamedTypeSymbol type, string name, Compilation compilation)
        => GetSupportedMembers(type, compilation).Any(m => m.Name == name);

    // Generic types, enums and delegates have none
    internal static bool HasSupportedMembers(INamedTypeSymbol type)
        => !type.IsGenericType && type.TypeKind is (TypeKind.Class or TypeKind.Struct or TypeKind.Interface);

    internal static bool IsSupported(ISymbol member, Compilation compilation)
    {
        // Attributes last, they're the most expensive
        if (!member.IsStatic || member.IsAbstract || member.IsVirtual)
        {
            return false;
        }

        var within = compilation.Assembly;
        return member switch
        {
            IMethodSymbol { MethodKind: MethodKind.Ordinary } method
                => compilation.IsSymbolAccessibleWithin(method, within)
                    && method.Parameters.Length < 16
                    && SourceGeneration.Signatures.IsSupported(method)
                    && !IsObsoleteError(method),
            IPropertySymbol { IsIndexer: false } property
                => SourceGeneration.Signatures.IsSupported(property)
                    && GetAccessors(property, within, compilation) is not (false, false)
                    && !IsObsoleteError(property),
            _ => false,
        };
    }

    // System_DateTimeStaticMembers for DateTime
    internal static string GetClassName(INamedTypeSymbol type)
    {
        var name = MembersEmitter.GetClassName(type);
        return name.Substring(0, name.Length - "MockMembers".Length) + "StaticMembers";
    }

    private static MethodModel GetMethod(List<CallbackModel> callbacks, INamedTypeSymbol type, IMethodSymbol method, Compilation compilation)
    {
        var (kind, result) = MembersEmitter.GetResult(method.ReturnType, method.ReturnsVoid);
        return new MethodModel(
            MembersEmitter.Escape(method.Name),
            $"{type.Name}.{method.Name}",
            MembersEmitter.FormatTypeParameters(method.TypeParameters),
            MembersEmitter.GetParameters(method.Parameters),
            MembersEmitter.FormatConstraints(method.TypeParameters),
            result,
            MembersEmitter.GetCallback(callbacks, GetContainer(type), [], method, GetSuffix(type, method, compilation), result),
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

    // [Obsolete(..., true)] doesn't compile even with warnings off
    private static bool IsObsoleteError(ISymbol member)
        => member.GetAttributes().Any(static a => a.AttributeClass?.ToDisplayString() == "System.ObsoleteAttribute"
            && a.ConstructorArguments.Length == 2 && a.ConstructorArguments[1].Value is true);
}
