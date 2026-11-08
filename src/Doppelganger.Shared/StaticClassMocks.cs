using System.Collections.Immutable;
using System.Runtime.CompilerServices;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;

namespace SourceGeneration;

/// <summary>
/// The mock classes that <c>[assembly: StaticMock(typeof(File))]</c> declares for static classes. The Doppelganger
/// generator generates them, and the analyzer reports declarations it can't generate.
/// </summary>
internal static class StaticClassMocks
{
    public const string AttributeName = "Doppelganger.StaticMockAttribute";

    private static readonly ConditionalWeakTable<Compilation, StrongBox<ImmutableArray<StaticClassMock>>> _cache = new();

    /// <summary>
    /// Every declaration in the compilation's assembly, the ones that can't be generated included, in source order.
    /// </summary>
    public static ImmutableArray<StaticClassMock> GetAll(Compilation compilation)
        => _cache.GetValue(compilation, static c => new StrongBox<ImmutableArray<StaticClassMock>>(Read(c))).Value;

    /// <summary>
    /// The declaration of the mock class named <paramref name="name"/> that can be generated, or null.
    /// </summary>
    public static StaticClassMock? Find(Compilation compilation, string name)
        => GetAll(compilation).FirstOrDefault(m => m.Problem is null && m.Name == name);

    private static ImmutableArray<StaticClassMock> Read(Compilation compilation)
    {
        var builder = ImmutableArray.CreateBuilder<StaticClassMock>();
        var names = new HashSet<string>(StringComparer.Ordinal);
        var types = new Dictionary<INamedTypeSymbol, string>(SymbolEqualityComparer.Default);
        foreach (var attribute in compilation.Assembly.GetAttributes())
        {
            if (attribute.AttributeClass?.ToDisplayString() != AttributeName)
            {
                continue;
            }

            var type = attribute.ConstructorArguments.Length == 1 ? attribute.ConstructorArguments[0].Value as INamedTypeSymbol : null;
            var explicitName = attribute.NamedArguments.FirstOrDefault(static a => a.Key == "Name").Value.Value as string;
            var name = explicitName ?? (type is null ? string.Empty : type.Name + "Mock");

            var problem = type switch
            {
                null => StaticClassMockProblem.NotAType,
                { IsStatic: false } => StaticClassMockProblem.NotStatic,
                _ when IsGeneric(type) => StaticClassMockProblem.Generic,
                _ when !compilation.IsSymbolAccessibleWithin(type, compilation.Assembly) => StaticClassMockProblem.Inaccessible,
                _ when !SyntaxFacts.IsValidIdentifier(name) || SyntaxFacts.GetKeywordKind(name) != SyntaxKind.None => StaticClassMockProblem.InvalidName,

                // The same class declared again, in another file or project part, generates its mock once
                _ when types.TryGetValue(type!, out var declared) => declared == name ? StaticClassMockProblem.Repeated : StaticClassMockProblem.DuplicateType,
                _ when !names.Add(name) => StaticClassMockProblem.DuplicateName,
                _ => (StaticClassMockProblem?)null,
            };

            if (problem is null)
            {
                types.Add(type!, name);
            }

            builder.Add(new StaticClassMock(type, name, attribute, problem));
        }

        return builder.ToImmutable();
    }

    private static bool IsGeneric(INamedTypeSymbol? type)
        => type is not null && (type.IsGenericType || IsGeneric(type.ContainingType));
}
