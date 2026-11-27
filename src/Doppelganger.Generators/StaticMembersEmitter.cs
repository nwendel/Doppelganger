using System.Collections.Immutable;
using System.Text;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace Doppelganger.Generators;

/// <summary>
/// Emits the static members of a type used as <c>StaticMock&lt;T&gt;</c>, as C# 14 extension members on
/// <c>IStaticMembers&lt;T&gt;</c>, with the same parameters and setup types as <see cref="MembersEmitter"/> gives instance
/// members, and those of a static class on its generated mock class. Also emits the mock classes themselves, and the
/// registration of the statics that Setup and Verify lambdas name, which a static mock records from its creation. The
/// text is in <c>Templates/StaticMembers.scriban</c> and <c>Templates/StaticClassMocks.scriban</c>.
/// </summary>
internal static class StaticMembersEmitter
{
    public const string ReceiverName = "Doppelganger.IStaticMembers<T>";

    // The statics of a type that get a setup member
    private static readonly SymbolCache<ImmutableArray<ISymbol>> _supportedMembers = new();

    /// <summary>
    /// The source with the static members of <paramref name="type"/> on <c>IStaticMembers&lt;T&gt;</c>, to be rendered.
    /// </summary>
    public static SourceModel GetSource(INamedTypeSymbol type, Compilation compilation)
    {
        var className = GetClassName(type);
        return new SourceModel($"{className}.g.cs", "StaticMembers", GetModel(type, "Doppelganger", className, mockClass: false, compilation));
    }

    /// <summary>
    /// Emits the mock classes of static classes, such as <c>FileStaticMock</c> for <c>File</c>, without their setup
    /// members: a <c>StaticClassMock</c> in the class's namespace, with an empty nested <c>Members</c> class.
    /// </summary>
    public static string EmitMockClasses(IReadOnlyList<StaticClassInfo> classes)
        => Templates.Templates.Render("StaticClassMocks", new StaticClassMocksModel(classes));

    /// <summary>
    /// The source with the setup members of the static class <paramref name="type"/>'s mock class, to be rendered: the
    /// part of its nested <c>Members</c> class that holds them.
    /// </summary>
    public static SourceModel GetMockClassMembersSource(INamedTypeSymbol type, Compilation compilation)
    {
        var info = StaticClassInfo.From(type);

        // The full name keeps its dots, so A_B.C and A.B_C don't share a hint name
        return new SourceModel($"{info.FullMockName}.Members.g.cs", "StaticMembers", GetModel(type, info.Namespace, info.MockName, mockClass: true, compilation));
    }

    /// <summary>
    /// The fully qualified name of the static class <paramref name="type"/>'s mock class, such as
    /// <c>global::System.IO.FileStaticMock</c>.
    /// </summary>
    public static string GetMockClassName(INamedTypeSymbol type) => "global::" + StaticClassInfo.From(type).FullMockName;

    private static StaticMembersModel GetModel(INamedTypeSymbol type, string @namespace, string className, bool mockClass, Compilation compilation)
    {
        var typeName = type.ToDisplayString(MembersEmitter.Format);
        var members = new EquatableList<object>();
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

        return new StaticMembersModel(@namespace, className, MembersEmitter.EscapeXml(type.ToDisplayString()), typeName, members, mockClass);
    }

    /// <summary>
    /// The static class of the generated mock class whose <c>Setup</c> or <c>Verify</c> lambda has
    /// <paramref name="receiver"/> as its parameter, or null. The generated class isn't part of the compilation the
    /// generator sees, so the lambda is unbound: the class is found by the name of the mock's (error) type, such as
    /// <c>FileStaticMock</c> in <c>var file = new FileStaticMock(); file.Setup(s =&gt; s.ReadAllText(...))</c>, as
    /// written where the lambda is.
    /// </summary>
    internal static INamedTypeSymbol? FindMockClass(SemanticModel model, ExpressionSyntax receiver, CancellationToken cancellationToken)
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

        return StaticClassMocks.Resolve(model, call.SpanStart, mock.Name, mock.ContainingNamespace);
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
    /// <remarks>
    /// Worked out once per type: lambdas name the statics, and their calls are intercepted, many times over.
    /// </remarks>
    internal static ImmutableArray<ISymbol> GetSupportedMembers(INamedTypeSymbol type, Compilation compilation)
        => _supportedMembers.Get(type, compilation, static (t, c) => HasSupportedMembers(t) ? [.. t.GetMembers().Where(m => IsSupported(m, c))] : []);

    /// <summary>
    /// Whether <paramref name="type"/> has a static named <paramref name="name"/> that gets a setup member.
    /// </summary>
    internal static bool HasSupportedMember(INamedTypeSymbol type, string name, Compilation compilation)
        => GetSupportedMembers(type, compilation).Any(m => m.Name == name);

    // Generic types and those that can't have statics, such as enums and delegates, have none
    internal static bool HasSupportedMembers(INamedTypeSymbol type)
        => !type.IsGenericType && type.TypeKind is (TypeKind.Class or TypeKind.Struct or TypeKind.Interface);

    /// <summary>
    /// Whether <paramref name="member"/>, of a type that <see cref="HasSupportedMembers"/>, gets a setup member.
    /// </summary>
    internal static bool IsSupported(ISymbol member, Compilation compilation)
    {
        // The attributes are read last, as reading them costs most
        if (!member.IsStatic || member.IsAbstract || member.IsVirtual)
        {
            return false;
        }

        var within = compilation.Assembly;
        return member switch
        {
            IMethodSymbol { MethodKind: MethodKind.Ordinary, IsGenericMethod: false } method
                => compilation.IsSymbolAccessibleWithin(method, within)
                    && method.Parameters.Length < 16
                    && method.Parameters.All(static p => p.RefKind == RefKind.None)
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
