using System.Collections.Immutable;
using System.Globalization;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;

namespace SourceGeneration;

// Compiled into both generators
internal static class Parameters
{
    private static readonly SymbolDisplayFormat _typeFormat = SymbolDisplayFormat.FullyQualifiedFormat;

    // Only trailing parameters can be optional, so a default C# can't express makes the ones before it required too.
    // paramsDefault null keeps params required.
    public static string?[] GetDefaults(ImmutableArray<IParameterSymbol> parameters, Func<IParameterSymbol, string?>? paramsDefault = null)
    {
        var defaults = new string?[parameters.Length];
        for (var i = parameters.Length - 1; i >= 0; i--)
        {
            var parameter = parameters[i];
            var value = parameter.IsParams ? paramsDefault?.Invoke(parameter) : FormatDefault(parameter);
            if (value is null)
            {
                if (parameter.IsParams && i == parameters.Length - 1)
                {
                    continue;
                }

                break;
            }

            defaults[i] = value;
        }

        return defaults;
    }

    // Null when C# can't express it, such as a DateTime constant from metadata
    public static string? FormatDefault(IParameterSymbol parameter)
    {
        if (!parameter.HasExplicitDefaultValue)
        {
            return null;
        }

        var type = parameter.Type;
        var value = parameter.ExplicitDefaultValue;
        if (value is null)
        {
            return type switch
            {
                { IsValueType: true } when type.OriginalDefinition.SpecialType != SpecialType.System_Nullable_T => "default",
                ITypeParameterSymbol => type.NullableAnnotation == NullableAnnotation.NotAnnotated ? "default!" : "default",
                { IsReferenceType: true, NullableAnnotation: NullableAnnotation.NotAnnotated } => "null!",
                _ => "null",
            };
        }

        var underlying = type is INamedTypeSymbol { OriginalDefinition.SpecialType: SpecialType.System_Nullable_T } nullable
            ? nullable.TypeArguments[0]
            : type;

        if (underlying is INamedTypeSymbol { TypeKind: TypeKind.Enum } @enum)
        {
            var member = @enum.GetMembers().OfType<IFieldSymbol>().FirstOrDefault(f => f.HasConstantValue && Equals(f.ConstantValue, value));
            var enumType = @enum.ToDisplayString(_typeFormat);
            if (member is not null)
            {
                return $"{enumType}.{Escape(member.Name)}";
            }

            var number = FormatNumber(value);
            return number is null ? null : $"({enumType})({number})";
        }

        return value switch
        {
            string text when underlying.SpecialType is SpecialType.System_String or SpecialType.System_Object => SymbolDisplay.FormatLiteral(text, quote: true),
            char character when underlying.SpecialType == SpecialType.System_Char => SymbolDisplay.FormatLiteral(character, quote: true),
            bool boolean when underlying.SpecialType == SpecialType.System_Boolean => boolean ? "true" : "false",
            _ when underlying.SpecialType == GetSpecialType(value) => FormatNumber(value),
            _ => null,
        };
    }

    // Types from a nullable-oblivious context can't be written with annotations enabled
    public static bool IsOblivious(ITypeSymbol type) => type switch
    {
        { NullableAnnotation: NullableAnnotation.None, IsReferenceType: true } => true,
        ITypeParameterSymbol { NullableAnnotation: NullableAnnotation.None, IsValueType: false } => true,
        IArrayTypeSymbol array => IsOblivious(array.ElementType),
        INamedTypeSymbol named => named.TypeArguments.Any(IsOblivious) || (named.ContainingType is { } containing && IsOblivious(containing)),
        _ => false,
    };

    private static string? FormatNumber(object value) => value switch
    {
        double number when double.IsNaN(number) => "double.NaN",
        double number when double.IsPositiveInfinity(number) => "double.PositiveInfinity",
        double number when double.IsNegativeInfinity(number) => "double.NegativeInfinity",
        double number => number.ToString("R", CultureInfo.InvariantCulture),
        float number when float.IsNaN(number) => "float.NaN",
        float number when float.IsPositiveInfinity(number) => "float.PositiveInfinity",
        float number when float.IsNegativeInfinity(number) => "float.NegativeInfinity",
        float number => number.ToString("R", CultureInfo.InvariantCulture) + "F",
        decimal number => number.ToString(CultureInfo.InvariantCulture) + "M",
        long number => number.ToString(CultureInfo.InvariantCulture) + "L",
        ulong number => number.ToString(CultureInfo.InvariantCulture) + "UL",
        uint number => number.ToString(CultureInfo.InvariantCulture) + "U",
        int or short or ushort or byte or sbyte => Convert.ToString(value, CultureInfo.InvariantCulture),
        _ => null,
    };

    private static SpecialType GetSpecialType(object value) => value switch
    {
        double => SpecialType.System_Double,
        float => SpecialType.System_Single,
        decimal => SpecialType.System_Decimal,
        long => SpecialType.System_Int64,
        ulong => SpecialType.System_UInt64,
        int => SpecialType.System_Int32,
        uint => SpecialType.System_UInt32,
        short => SpecialType.System_Int16,
        ushort => SpecialType.System_UInt16,
        byte => SpecialType.System_Byte,
        sbyte => SpecialType.System_SByte,
        _ => SpecialType.None,
    };

    private static string Escape(string name) => SyntaxFacts.GetKeywordKind(name) != SyntaxKind.None ? "@" + name : name;
}
